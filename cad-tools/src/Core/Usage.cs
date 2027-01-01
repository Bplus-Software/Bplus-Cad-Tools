using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace BPlus.LiveMap.Core
{
    /// <summary>Tiny key=value text file (no JSON library, so nothing can clash with AutoCAD's own assemblies).</summary>
    public sealed class KvFile
    {
        readonly string _path; readonly Dictionary<string, string> _d = new Dictionary<string, string>();
        DateTime _loaded;
        public KvFile(string path)
        {
            _path = path;
            if (!TryRead(path) && File.Exists(path + ".bak")) { _d.Clear(); if (TryRead(path + ".bak")) LoadNote = "The settings file could not be read; the last good copy (.bak) was used."; }
            try { if (File.Exists(path)) _loaded = File.GetLastWriteTimeUtc(path); } catch { }
        }
        /// <summary>Set when the settings file was unreadable or empty (so the caller can log it).</summary>
        public string LoadNote = "";
        bool TryRead(string p)
        {
            try { if (!File.Exists(p)) return true; foreach (var line in File.ReadAllLines(p)) { int i = line.IndexOf('='); if (i > 0) _d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim(); } return _d.Count > 0 || new FileInfo(p).Length == 0 ? _d.Count > 0 : true; }
            catch (Exception e) { LoadNote = "The settings file could not be read (" + e.Message + ")."; return false; }
        }
        /// <summary>Reads a value. If the file was changed by something else (the B+ CAD Tools window, which runs outside AutoCAD),
        /// it is read again first, so a setting changed there is used by the tool without restarting AutoCAD.</summary>
        public string Get(string k, string def = "")
        {
            ReloadIfChanged();
            string v; return _d.TryGetValue(k, out v) ? v : def;
        }

        DateTime _checked;
        void ReloadIfChanged()
        {
            try
            {
                var now = DateTime.UtcNow;
                if ((now - _checked).TotalMilliseconds < 1500) return;   // cheap: at most every second and a half
                _checked = now;
                var fi = new FileInfo(_path);
                if (!fi.Exists) return;
                if (fi.LastWriteTimeUtc <= _loaded) return;
                // Keep what is in hand when the file on disk is unreadable or empty: a half-written file must not empty the settings.
                var before = new Dictionary<string, string>(_d);
                _d.Clear();
                bool ok = TryRead(_path) && _d.Count > 0;
                if (!ok && File.Exists(_path + ".bak")) { _d.Clear(); ok = TryRead(_path + ".bak") && _d.Count > 0; }
                if (!ok) { _d.Clear(); foreach (var kv in before) _d[kv.Key] = kv.Value; }
                else _loaded = fi.LastWriteTimeUtc;
            }
            catch { }
        }
        public int GetInt(string k, int def) { int v; return int.TryParse(Get(k), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def; }
        public long GetLong(string k, long def) { long v; return long.TryParse(Get(k), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def; }
        public void Set(string k, string v) { _d[k] = v; }
        public void Set(string k, int v) { _d[k] = v.ToString(CultureInfo.InvariantCulture); }
        public void Set(string k, long v) { _d[k] = v.ToString(CultureInfo.InvariantCulture); }
        /// <summary>Written to a temporary file first and swapped in, with one .bak kept, so a crash or full disk cannot leave a half-written settings file.</summary>
        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            var lines = new List<string>(); foreach (var kv in _d) lines.Add(kv.Key + "=" + kv.Value);
            string tmp = _path + ".tmp"; File.WriteAllLines(tmp, lines);
            try { _loaded = DateTime.UtcNow; _checked = DateTime.UtcNow; } catch { }
            if (File.Exists(_path)) { try { File.Copy(_path, _path + ".bak", true); } catch { } File.Replace(tmp, _path, null); } else File.Move(tmp, _path);
        }
    }

    /// <summary>Counts billable tile requests per calendar month (counts only, no map content).</summary>
    public sealed class UsageCounter
    {
        readonly KvFile _f; readonly Func<DateTime> _now;
        public UsageCounter(string path, Func<DateTime> now = null) { _f = new KvFile(path); _now = now ?? (() => DateTime.UtcNow); }
        string Month() { return _now().ToString("yyyy-MM", CultureInfo.InvariantCulture); }
        public int ThisMonth { get { return _f.Get("month") == Month() ? _f.GetInt("count", 0) : 0; } }
        /// <summary>Bytes of map pictures fetched this calendar month, so the cost can be seen and capped.</summary>
        public long BytesThisMonth { get { return _f.Get("month") == Month() ? _f.GetLong("bytes", 0) : 0; } }
        public double MegabytesThisMonth { get { return Math.Round(BytesThisMonth / 1048576.0, 1); } }
        public void Add(int n)
        {
            if (_f.Get("month") != Month()) { _f.Set("month", Month()); _f.Set("count", 0); _f.Set("bytes", 0); }
            _f.Set("count", _f.GetInt("count", 0) + n);
            try { _f.Save(); } catch { }
        }
        public void AddBytes(long n)
        {
            if (n <= 0) return;
            if (_f.Get("month") != Month()) { _f.Set("month", Month()); _f.Set("count", 0); _f.Set("bytes", 0); }
            _f.Set("bytes", _f.GetLong("bytes", 0) + n);
            try { _f.Save(); } catch { }
        }
    }
}
