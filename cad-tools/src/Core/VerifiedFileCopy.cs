using System;
using System.IO;
using System.Security.Cryptography;

namespace BPlus.LiveMap.Core
{
    // Only a verified scratch file is promoted; source is opened read-only and never used as a save target.
    public static class VerifiedFileCopy
    {
        public static string Create(string source, Action<string, string> buildAndVerify, Action beforePublish)
        {
            source = Path.GetFullPath(source);
            if (!string.Equals(Path.GetExtension(source), ".dwg", StringComparison.OrdinalIgnoreCase)) throw new IOException("The source must be a saved DWG.");
            var parent = Path.GetDirectoryName(source);
            var stage = Path.Combine(parent, ".bplus-units-" + Guid.NewGuid().ToString("N"));
            var scratch = Path.Combine(stage, "source.dwg");
            var result = Path.Combine(stage, "verified.dwg");
            Directory.CreateDirectory(stage);
            try
            {
                string initial;
                using (var input = Read(source))
                using (var output = new FileStream(scratch, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    initial = Fingerprint(input);
                    input.Position = 0;
                    input.CopyTo(output);
                    output.Flush(true);
                }
                using (var check = Read(scratch)) if (Fingerprint(check) != initial) throw new IOException("The drawing changed while its copy was being made.");
                buildAndVerify(scratch, result);
                if (!File.Exists(result)) throw new IOException("No verified drawing was produced.");
                beforePublish();
                using (var latest = Read(source)) if (Fingerprint(latest) != initial) throw new IOException("The source drawing changed during conversion. No result was published.");
                for (int n = 1; n <= 1000; n++)
                {
                    var final = Path.Combine(parent, Path.GetFileNameWithoutExtension(source) + "_meters" + (n == 1 ? "" : "-" + n) + ".dwg");
                    try { File.Move(result, final); return final; }
                    catch (IOException) when (File.Exists(final)) { }
                }
                throw new IOException("No unused result name could be found.");
            }
            finally { try { Directory.Delete(stage, true); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
        static FileStream Read(string path) => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        static string Fingerprint(Stream stream) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)); }
    }
}
