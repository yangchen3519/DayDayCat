using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Reflection;
using System.Security.Cryptography;

namespace DayDayCat
{
    static class CatPacks
    {
        static readonly Assembly App = Assembly.GetExecutingAssembly();
        static readonly Dictionary<string,string> Digests = new Dictionary<string,string>();
        static readonly Dictionary<string,Tuple<long,long>> Clips = new Dictionary<string,Tuple<long,long>>();
        static readonly Dictionary<string,MemoryMappedFile> Loaded = new Dictionary<string,MemoryMappedFile>();

        static CatPacks()
        {
            var stream = App.GetManifestResourceStream("packs.index");
            if (stream == null) return;
            using (var reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    var parts = line.Split(' ');
                    if (parts.Length == 2) Digests.Add(parts[0], parts[1]);
                    else Clips.Add(parts[0], Tuple.Create(long.Parse(parts[1]), long.Parse(parts[2])));
                }
            }
        }

        static string PackPath(string breed)
        {
            return Path.Combine(Path.GetDirectoryName(App.Location), breed + ".catpack");
        }

        public static bool Available(string breed)
        {
            return !Digests.ContainsKey(breed) || File.Exists(PackPath(breed));
        }

        // Keep a verified read-only mapping for the process lifetime. Foreground and
        // prefetch decoders use independent views of the same file.
        public static bool TryLoad(string breed)
        {
            string expected;
            if (!Digests.TryGetValue(breed, out expected)) return true;
            lock (Loaded)
            {
                if (Loaded.ContainsKey(breed)) return true;
                try
                {
                    using (var file = File.OpenRead(PackPath(breed)))
                    using (var sha = SHA256.Create())
                    {
                        if (Convert.ToBase64String(sha.ComputeHash(file)) != expected) return false;
                        Loaded.Add(breed, MemoryMappedFile.CreateFromFile(file, null, 0,
                            MemoryMappedFileAccess.Read, HandleInheritability.None, true));
                        return true;
                    }
                }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
            }
        }

        public static Stream Open(string resource)
        {
            Tuple<long,long> range;
            if (!Clips.TryGetValue(resource, out range)) return App.GetManifestResourceStream(resource);
            string breed = resource.Substring(0, resource.IndexOf('.'));
            lock (Loaded)
                return Loaded[breed].CreateViewStream(range.Item1, range.Item2, MemoryMappedFileAccess.Read);
        }
    }
}
