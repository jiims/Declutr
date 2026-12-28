// Keeps the app up to date. This is the only part that goes online, and it sends nothing but the request itself.
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Declutr
{
    enum Found { Nothing, Installed, NoAnswer, NotGenuine, CantReplace }

    /// <summary>
    /// A release holds Declutr.exe and update.txt: the version, the exe's SHA-256, and a signature over both. The key that signs is only on
    /// the maker's PC, so a file that someone else puts on GitHub, or an old version dressed up as a new one, is refused.
    /// </summary>
    class Updater
    {
        public const string Page = "https://github.com/jiims/Declutr/releases/latest";
        const string Site = "https://github.com/jiims/Declutr/releases/", PublicKey = "<RSAKeyValue><Modulus>vHVgW3M5cVco/KAdjBISvw07y55LmhNUt884MoNBIpDbPfCi2J9fqxZVQ4V2Oms3jc7PFMlBIa6E4tGgOOFhkKnE6H1TeVSNpZQaLVNQuiyffLcU9riMQTrXav6ztY6vD7XTgW1AfCpcj1FiHI9b6h+2oFxSsyzCk98trUQOGYO87cqDJ5AdtQWSDiGZ7HNjmnUUwTuB6H8z/UAdPZNjXkpY3eg0q5GOeMZjENfS2EuAqkKrXMWXCjrPTxSO2d77fplydQB0V6+OT9hademvazr3DNs+6d5dgsV5jJXfdt4VzcqMEnrKaVAeeyQw36wYe4RAEZtgZl7E5lscy1ldSoQTTgP9twO9Ulx838YiS6Q3T2MotkzWn8zBDUc2NuXC7cJdibYGnb1a6+n5Jhz/iBkoxH39nOAp5JHsVg2hB9k1l/T/Xb/bHK6R0cSD7to9AXdWINlEyF9Z/MMQ8rbqfyAwDpQngI60VBQZmceczimTLJAQJWtzbmE7lEwhl7Ed</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
        const int MostNote = 10000, MostApp = 50 << 20;

        readonly string exe, data, key; readonly Version now; readonly Func<string, int, byte[]> get;
        public string NewVersion { get; private set; }

        public Updater(string exe, string dataDir) : this(exe, dataDir, App.Version, PublicKey, Download) { }
        public Updater(string exe, string dataDir, string version, string key, Func<string, int, byte[]> get) { this.exe = exe; data = dataDir; now = new Version(version); this.key = key; this.get = get; }

        /// <summary>Takes a while, so call it from a background thread. The new version is used the next time the app starts.</summary>
        public Found Run()
        {
            string fresh = exe + ".new";
            try
            {
                var note = Read(Encoding.UTF8.GetString(get(Site + "latest/download/update.txt", MostNote)));
                string v, sha, sig; Version version;
                if (!note.TryGetValue("version", out v) || !note.TryGetValue("sha256", out sha) || !note.TryGetValue("signature", out sig) || !Regex.IsMatch(v, @"^\d+(\.\d+){1,3}$") || !Version.TryParse(v, out version)) return Found.NotGenuine;
                if (version <= now || v == NewVersion) return Found.Nothing;
                if (!Genuine(v, sha, sig)) return Found.NotGenuine;
                byte[] app = get(Site + "download/v" + v + "/Declutr.exe", MostApp);
                if (!string.Equals(Sha(app), sha, StringComparison.OrdinalIgnoreCase)) return Found.NotGenuine;
                try { File.WriteAllBytes(fresh, app); Swap(fresh); }
                catch (IOException) { return Found.CantReplace; }
                catch (UnauthorizedAccessException) { return Found.CantReplace; }
                NewVersion = v; return Found.Installed;
            }
            catch (WebException) { return Found.NoAnswer; }
            catch (IOException) { return Found.NoAnswer; }
            finally { try { File.Delete(fresh); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }

        static Dictionary<string, string> Read(string text)
        {
            var d = new Dictionary<string, string>();
            foreach (string line in text.Split('\n')) { int eq = line.IndexOf('='); if (eq > 0) d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim(); }
            return d;
        }
        static string Sha(byte[] b) { using (var s = new SHA256Cng()) return BitConverter.ToString(s.ComputeHash(b)).Replace("-", "").ToLowerInvariant(); }

        bool Genuine(string version, string sha, string signature)
        {
            try
            {
                using (var rsa = new RSACryptoServiceProvider())
                {
                    rsa.PersistKeyInCsp = false; rsa.FromXmlString(key);
                    return rsa.VerifyData(Encoding.UTF8.GetBytes("Declutr update\n" + version + "\n" + sha.ToLowerInvariant()), Convert.FromBase64String(signature), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
                }
            }
            catch (FormatException) { return false; }
            catch (CryptographicException) { return false; }
        }

        // Windows won't overwrite an app that is running, but it will rename it. The old one is kept in the data folder, in case the new one is bad.
        void Swap(string fresh)
        {
            string old = Path.Combine(data, "previous version.exe");
            for (int n = 2; ; n++)
            {
                try { File.Delete(old); break; }
                catch (UnauthorizedAccessException) { if (n > 20) throw; old = Path.Combine(data, "previous version " + n + ".exe"); }      // still running
            }
            File.Move(exe, old);
            try { File.Move(fresh, exe); } catch { File.Move(old, exe); throw; }
        }

        static byte[] Download(string url, int most)
        {
            var r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = App.Name; r.Timeout = r.ReadWriteTimeout = 20000;
            using (var a = r.GetResponse())
            {
                if (a.ResponseUri.Scheme != "https") throw new WebException("Not a safe connection.");
                using (var s = a.GetResponseStream()) using (var m = new MemoryStream())
                {
                    var b = new byte[1 << 16]; int n;
                    while ((n = s.Read(b, 0, b.Length)) > 0) { m.Write(b, 0, n); if (m.Length > most) throw new WebException("Too big."); }
                    return m.ToArray();
                }
            }
        }
    }
}
