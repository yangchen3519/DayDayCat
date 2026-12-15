using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace DayDayCat
{
    // Presets are starting points. A custom URL can be a base or the complete
    // Responses / Chat Completions path. Never carry a key between endpoints.
    internal sealed class ModelHost
    {
        internal const string Default = "https://api.openai.com/v1/responses";
        internal static readonly ModelHost[] Choices = {
            new ModelHost("OpenAI", Default, "gpt-5.4-mini", "OPENAI_API_KEY"),
            new ModelHost("DeepSeek", "https://api.deepseek.com", "deepseek-flash", "DEEPSEEK_API_KEY"),
            new ModelHost("通义千问 · 阿里云百炼", "https://{WorkspaceId}.cn-beijing.maas.aliyuncs.com/compatible-mode/v1", "qwen-plus"),
            new ModelHost("Kimi · 月之暗面", "https://api.moonshot.cn/v1", "kimi-k3.1-pro", "MOONSHOT_API_KEY"),
            new ModelHost("智谱 GLM", "https://open.bigmodel.cn/api/paas/v4", "glm-5.4", "ZHIPUAI_API_KEY"),
            new ModelHost("Gemini", "https://generativelanguage.googleapis.com/v1beta/openai", "gemini-4-hydrogen", "GEMINI_API_KEY"),
            new ModelHost("Claude", "https://api.anthropic.com/v1", "claude-sonnet-4-6", "ANTHROPIC_API_KEY"),
            new ModelHost("自定义兼容接口", "", "")
        };

        public readonly string Name, Address, Model, Variable;
        ModelHost(string name, string address, string model, string variable = null)
        {
            Name = name; Address = address; Model = model; Variable = variable;
        }
        public override string ToString() { return Name; }

        public static string Endpoint(string address)
        {
            Uri uri;
            if (String.IsNullOrWhiteSpace(address) || address.Contains("{") ||
                !Uri.TryCreate(address.Trim(), UriKind.Absolute, out uri) ||
                !(uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback) ||
                uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0) return null;
            string url = uri.AbsoluteUri.TrimEnd('/');
            return url.EndsWith("/responses", StringComparison.Ordinal) ||
                url.EndsWith("/chat/completions", StringComparison.Ordinal) ? url : url + "/chat/completions";
        }

        public static ModelHost For(string url)
        {
            return Choices.FirstOrDefault(p => Endpoint(p.Address) == url && url != null) ?? Choices.Last();
        }

        public static string KeyFile(string url)
        {
            if (url == Default) return "openai.bin";
            using (var hash = SHA256.Create())
                return "key-" + BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(url))).Replace("-", "") + ".bin";
        }
    }
}
