using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace BPlus.LiveMap
{
    /// <summary>The Google API key lives only on this PC, encrypted for the current Windows user (DPAPI). It is never logged.</summary>
    static class KeyStore
    {
        static string _cached;
        public static bool HasKey { get { return File.Exists(Paths.KeyFile); } }
        static string _esri;
        public static bool HasEsriKey { get { return File.Exists(Paths.EsriKeyFile); } }

        /// <summary>The Esri key is a separate item so switching source never overwrites the other key.</summary>
        public static string GetEsri()
        {
            if (_esri != null) return _esri;
            try
            {
                if (!File.Exists(Paths.EsriKeyFile)) return "";
                byte[] raw = ProtectedData.Unprotect(File.ReadAllBytes(Paths.EsriKeyFile), Encoding.UTF8.GetBytes("BPlus.LiveMap.Esri"), DataProtectionScope.CurrentUser);
                _esri = Encoding.UTF8.GetString(raw);
                return _esri;
            }
            catch (Exception e) { Log.Write("Esri key could not be read: " + e.GetType().Name); return ""; }
        }

        public static void SetEsri(string key)
        {
            key = (key ?? "").Trim();
            if (key.Length == 0) { try { File.Delete(Paths.EsriKeyFile); } catch { } _esri = null; return; }
            byte[] enc = ProtectedData.Protect(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes("BPlus.LiveMap.Esri"), DataProtectionScope.CurrentUser);
            File.WriteAllBytes(Paths.EsriKeyFile, enc);
            _esri = key;
        }

        public static string Get()
        {
            if (_cached != null) return _cached;
            try
            {
                if (!File.Exists(Paths.KeyFile)) return "";
                byte[] raw = ProtectedData.Unprotect(File.ReadAllBytes(Paths.KeyFile), Encoding.UTF8.GetBytes("BPlus.LiveMap"), DataProtectionScope.CurrentUser);
                _cached = Encoding.UTF8.GetString(raw);
                return _cached;
            }
            catch (Exception e) { Log.Write("Key could not be read: " + e.GetType().Name); return ""; }
        }

        public static void Set(string key)
        {
            key = (key ?? "").Trim();
            if (key.Length == 0) { try { File.Delete(Paths.KeyFile); } catch { } _cached = null; return; }
            byte[] enc = ProtectedData.Protect(Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes("BPlus.LiveMap"), DataProtectionScope.CurrentUser);
            File.WriteAllBytes(Paths.KeyFile, enc);
            _cached = key;
        }
    }
}
