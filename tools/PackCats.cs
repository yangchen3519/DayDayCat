using System;
using System.IO;
using System.Security.Cryptography;

// Only the EXE contains the offsets and digests. Packs contain unchanged motion bytes.
static class PackCats
{
    static void Main()
    {
        Directory.CreateDirectory(@"build\packs");
        using (var index = File.CreateText(@"build\packs.index"))
        using (var sha = SHA256.Create())
        foreach (string breed in new[] { "Ragdoll", "Siamese", "Tabby", "Blue", "Ginger", "Tuxedo", "Black", "Bangs" })
        {
            string path = Path.Combine(@"build\packs", breed + ".catpack");
            using (var output = File.Create(path))
            {
                foreach (string clip in new[] { "Blink", "Pet", "Eat", "Wand", "Ball", "Stretch", "Wash", "Nap", "Knock" })
                using (var input = File.OpenRead(Path.Combine(@"assets\motion", breed, clip + ".motion")))
                {
                    index.WriteLine("{0}.{1}.motion {2} {3}", breed, clip, output.Position, input.Length);
                    input.CopyTo(output);
                }
                output.Position = 0;
                index.WriteLine("{0} {1}", breed, Convert.ToBase64String(sha.ComputeHash(output)));
            }
        }
    }
}
