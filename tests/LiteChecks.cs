using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace DayDayCat
{
    public partial class Widget
    {
        static void Check(bool ok, string name)
        {
            if (!ok) throw new Exception(name);
        }

        [STAThread]
        public static int Main()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            string folder = AppDomain.CurrentDomain.BaseDirectory;
            string temp = Path.Combine(folder, Guid.NewGuid().ToString("N"));
            var widget = new Widget(new LocalStore(temp));
            widget.data.CatBreed = "Blue";
            widget.StartCat();
            Check(widget.activeBreed == "Calico" && widget.data.CatBreed == "Blue", "Offline fallback");
            widget.BuildAgenda();
            widget.Settings();
            widget.ClosePage();
            foreach (string id in Breeds)
            {
                if (id != "Calico")
                {
                    string pack = Path.Combine(folder, id + ".catpack");
                    using (var file = new FileStream(pack, FileMode.CreateNew)) file.WriteByte(0);
                    try
                    {
                        Check(!CatPacks.TryLoad(id), "Invalid pack accepted");
                        File.Copy(Path.Combine("build", "packs", id + ".catpack"), pack, true);
                        widget.ShowBreed(id);
                        Check(widget.activeBreed == id, "Load " + id);
                    }
                    finally { File.Delete(pack); }
                }
                foreach (Activity action in Enum.GetValues(typeof(Activity)))
                {
                    if (action == Activity.Rest) continue;
                    string name = id + "." + action;
                    var clip = new CatFilm(name);
                    Check(clip.At(clip.Duration / 2).Image != null, name);
                    using (var input = CatPacks.Open(name + ".motion"))
                    using (var original = File.OpenRead(Path.Combine("assets", "motion", id, action + ".motion")))
                    using (var hash = System.Security.Cryptography.SHA256.Create())
                        Check(hash.ComputeHash(input).SequenceEqual(hash.ComputeHash(original)), "Mismatched " + name);
                }
            }
            widget.Close();
            Directory.Delete(temp);
            app.Shutdown();
            Console.WriteLine("PASS. Offline fallback, corrupt packs, all 81 original motion streams.");
            return 0;
        }
    }
}
