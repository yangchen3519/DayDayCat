"""Windows app launcher and loopback server for DayDayUP."""

import argparse
import ctypes
import email.utils
from concurrent.futures import ThreadPoolExecutor
from datetime import datetime, timezone
from functools import partial
import html
from html.parser import HTMLParser
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import re
import subprocess
import threading
import time
from urllib.error import URLError
from urllib.parse import parse_qs, urljoin, urlsplit
from urllib.request import Request, urlopen
import xml.etree.ElementTree as ET


APP = 'DayDayUP'
HOST = '127.0.0.1'
PORT = 57231
WEB = Path(__file__).resolve().parent / 'web'
DATA = Path(os.getenv('LOCALAPPDATA', str(Path.home()))) / APP
FEEDS = {
    'NVIDIA 技术博客': 'https://developer.nvidia.com/blog/feed',
    'AMD ROCm 博客': 'https://rocm.blogs.amd.com/blog/atom.xml',
}
ASSETS = {
    '/': ('index.html', 'text/html'),
    '/styles.css': ('styles.css', 'text/css'),
    '/app.js': ('app.js', 'text/javascript'),
    '/data.js': ('data.js', 'text/javascript'),
}
TOPICS = {
    '存储架构': r'\b(kv[ -]?cache|cxl|hbm\w*|sram|memory|bandwidth)\b',
    '推理系统': r'\b(inference|prefill|decode|moe|vllm|serving|attention)\b',
    '计算架构': r'\b(gpus?|npus?|accelerators?|kernels?|cuda|rocm|profil\w+|tensor cores?|chiplets?|noc)\b',
}


class PlainText(HTMLParser):
    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.parts = []

    def handle_data(self, data):
        self.parts.append(data)


def clean(markup):
    parser = PlainText()
    parser.feed(html.unescape(markup or ''))
    return ' '.join(' '.join(parser.parts).split())


def publication_date(text):
    try:
        value = datetime.fromisoformat(text.replace('Z', '+00:00'))
    except ValueError:
        value = email.utils.parsedate_to_datetime(text)
    if value.tzinfo is None:
        value = value.replace(tzinfo=timezone.utc)
    return value.astimezone().date().isoformat()


def feed_items(data, source, feed_url):
    if b'<!DOCTYPE' in data.upper():
        raise ValueError('Unexpected feed declaration')
    root = ET.fromstring(data)
    atom_ns = '{http://www.w3.org/2005/Atom}'
    atom = root.tag == f'{atom_ns}feed'
    entries = root.findall(f'{atom_ns}entry') if atom else root.findall('./channel/item')
    if not atom and root.find('channel') is None:
        raise ValueError('Unrecognized feed format')
    items = []
    for entry in entries[:40]:
        if atom:
            title = clean(entry.findtext(f'{atom_ns}title'))
            description = clean(entry.findtext(f'{atom_ns}summary') or entry.findtext(f'{atom_ns}content'))
            date_text = entry.findtext(f'{atom_ns}published') or entry.findtext(f'{atom_ns}updated')
            link = next((tag.get('href') for tag in entry.findall(f'{atom_ns}link') if tag.get('rel', 'alternate') == 'alternate'), '')
        else:
            title = clean(entry.findtext('title'))
            description = clean(entry.findtext('description'))
            date_text = entry.findtext('pubDate')
            link = entry.findtext('link')
        url = urljoin(feed_url, link or '') if link else ''
        topic = next((name for name, pattern in TOPICS.items() if re.search(pattern, f'{title} {description[:280]}', re.I)), None)
        if not (title and url.startswith('https://') and date_text and topic):
            continue
        try:
            date = publication_date(date_text)
        except (TypeError, ValueError, OverflowError):
            continue
        snippet = description.split('. ', 1)[0] if '. ' in description else description
        summary = snippet[:155].rstrip() + ('…' if len(snippet) > 155 else '')
        sections = [['来源摘要', description[:950] + ('…' if len(description) > 950 else '')]] if description else []
        items.append({'title': title[:180], 'topic': topic, 'source': source, 'date': date, 'summary': summary, 'sections': sections, 'url': url})
    return sorted(items, key=lambda item: item['date'], reverse=True)[:6]


def fetch_feed(source, url):
    try:
        request = Request(url, headers={'User-Agent': 'DayDayUP/1.0 (personal RSS reader)', 'Accept': 'application/atom+xml, application/rss+xml, application/xml, text/xml, */*'})
        with urlopen(request, timeout=5) as response:
            data = response.read(2_000_001)
            if len(data) > 2_000_000:
                raise ValueError('Feed exceeds size limit')
            return feed_items(data, source, response.geturl())
    except (OSError, ValueError, ET.ParseError):
        return None


class NewsCache:
    def __init__(self, path):
        self.path = path
        self.lock = threading.Lock()
        self.last_attempt = 0
        self.last_success = False
        self.sources = {}
        try:
            payload = json.loads(path.read_text(encoding='utf-8'))
            self.sources = payload['sources']
            self.last_fetch = payload['checked']
        except (OSError, TypeError, ValueError, KeyError):
            self.last_fetch = 0

    def result(self, live=False):
        items = [item for source in self.sources.values() for item in source]
        return {'items': items, 'status': 'live' if live else 'cache' if items else 'offline'}

    def get(self, manual):
        with self.lock:
            now = time.time()
            if now - self.last_attempt < 60:
                return self.result(self.last_success)
            if not manual and now - self.last_fetch < 3600:
                return self.result(True)
            self.last_attempt = now
            with ThreadPoolExecutor(max_workers=len(FEEDS)) as executor:
                pending = {source: executor.submit(fetch_feed, source, url) for source, url in FEEDS.items()}
                fresh = {source: task.result() for source, task in pending.items()}
            successful = {source: items for source, items in fresh.items() if items is not None}
            self.last_success = bool(successful)
            if successful:
                self.sources.update(successful)
                self.last_fetch = now
                try:
                    self.path.parent.mkdir(parents=True, exist_ok=True)
                    temp = self.path.with_suffix('.tmp')
                    temp.write_text(json.dumps({'sources': self.sources, 'checked': now}, ensure_ascii=False), encoding='utf-8')
                    temp.replace(self.path)
                except OSError:
                    pass  # The current results remain available in memory.
            return self.result(self.last_success)


class DayDayServer(ThreadingHTTPServer):
    def __init__(self, port, data_path):
        super().__init__((HOST, port), Handler)
        self.news = NewsCache(data_path / 'news.json')
        self.last_activity = time.monotonic()


class Handler(BaseHTTPRequestHandler):
    def send_content(self, data, content_type='application/json', status=200):
        self.send_response(status)
        self.send_header('Content-Type', f'{content_type}; charset=utf-8')
        self.send_header('Content-Length', str(len(data)))
        self.send_header('Cache-Control', 'no-store')
        self.send_header('X-Content-Type-Options', 'nosniff')
        self.send_header('Content-Security-Policy', "default-src 'self'; style-src 'self' 'unsafe-inline'; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'")
        self.end_headers()
        try:
            self.wfile.write(data)
        except OSError:
            pass  # A window can close during a network refresh.

    def send_json(self, payload):
        self.send_content(json.dumps(payload, ensure_ascii=False).encode('utf-8'))

    def do_GET(self):
        port = self.server.server_port
        if self.headers.get('Host') != f'{HOST}:{port}':
            self.send_content(b'Invalid host', 'text/plain', 403)
            return
        route = urlsplit(self.path)
        self.server.last_activity = time.monotonic()
        if route.path in ASSETS:
            filename, content_type = ASSETS[route.path]
            self.send_content((WEB / filename).read_bytes(), content_type)
        elif route.path == '/api/health':
            self.send_json({'app': APP})
        elif route.path == '/api/news':
            refresh = parse_qs(route.query).get('refresh') == ['1']
            self.send_json(self.server.news.get(refresh))
        else:
            self.send_content(b'Not found', 'text/plain', 404)

    def log_message(self, *_args):
        pass


def browser_path():
    roots = [os.environ[key] for key in ('ProgramFiles(x86)', 'ProgramFiles', 'LOCALAPPDATA') if key in os.environ]
    for relative in ('Microsoft/Edge/Application/msedge.exe', 'Google/Chrome/Application/chrome.exe'):
        for root in roots:
            candidate = Path(root) / relative
            if candidate.is_file():
                return candidate
    raise OSError('Microsoft Edge or Google Chrome is required.')


def same_app(url):
    try:
        with urlopen(f'{url}/api/health', timeout=2) as response:
            return json.loads(response.read(256)).get('app') == APP
    except (OSError, ValueError, URLError):
        return False


def launch_window(url, data_path):
    subprocess.Popen([
        str(browser_path()), f'--app={url}/', f'--user-data-dir={data_path / "browser"}',
        '--window-size=520,840', '--no-first-run', '--disable-background-mode',
    ])


def run(serve_only, port, data_path):
    url = f'http://{HOST}:{port}'
    try:
        server = DayDayServer(port, data_path)
    except OSError:
        if not serve_only and same_app(url):
            launch_window(url, data_path)
            return
        raise
    with server:
        if serve_only:
            print(f'{APP} is available at http://{HOST}:{server.server_port}', flush=True)
            server.serve_forever()
            return
        server.timeout = 2
        launch_window(url, data_path)
        # Keep the local backend alive while the app window sends heartbeats.
        while time.monotonic() - server.last_activity < 180:
            server.handle_request()


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--serve', action='store_true', help='Serve the app over loopback without opening a window')
    parser.add_argument('--port', type=int, default=PORT)
    parser.add_argument('--data-dir', type=Path, default=DATA)
    args = parser.parse_args()
    try:
        run(args.serve, args.port, args.data_dir)
    except KeyboardInterrupt:
        pass
    except OSError as error:
        if args.serve or os.name != 'nt':
            raise
        ctypes.windll.user32.MessageBoxW(None, str(error), APP, 0x10)
