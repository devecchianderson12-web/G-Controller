using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace GControl
{
    // ======================================================================
    // Audio de todo Windows.
    //
    // El procesado lo hace Equalizer APO (código abierto), que queda instalado como efecto de audio
    // (APO) dentro del motor de audio de Windows. G Controller no procesa el sonido él mismo: escribe
    // la configuración de Equalizer APO y Windows la aplica a todo lo que suena (juegos, Discord, YouTube...).
    // Así no hace falta un dispositivo virtual, la latencia extra es casi nula y si G Controller se
    // cierra el sonido sigue funcionando con los últimos ajustes.
    //
    // Archivos: <config de Equalizer APO>\GController\gcontroller.txt (+ salas *.wav).
    // config.txt de Equalizer APO solo recibe una línea "Include:" que apunta a ese archivo.
    // ======================================================================

    // Un perfil de sonido: ecualizador de 10 bandas, refuerzo de graves y espacio virtual.
    class AudioProfile
    {
        public static readonly int[] Bands = { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
        public static readonly string[] SpaceModes = { "Gaming", "Entretenimiento", "Música" };

        public string Name = "Default";
        public bool EqOn;
        public float[] Eq = new float[10];      // -12..+12 dB
        public bool BassOn;
        public float BassDb = 6;                // 0..12 dB
        public float BassHz = 100;              // 40..250 Hz
        public bool SpaceOn;
        public int SpaceMode;                   // 0 Gaming, 1 Entretenimiento, 2 Música
        public float SpaceAmount = 50;          // 0..100 %

        public bool EqActive
        {
            get
            {
                if (!EqOn) return false;
                foreach (var g in Eq) if (Math.Abs(g) >= 0.05f) return true;
                return false;
            }
        }
        public bool BassActive { get { return BassOn && BassDb >= 0.05f; } }
        public bool SpaceActive { get { return SpaceOn && SpaceAmount >= 1; } }
        public bool IsFlat { get { return !EqActive && !BassActive && !SpaceActive; } }

        public AudioProfile Clone() { var p = Parse(Serialize()); p.Name = Name; return p; }

        public string Serialize()
        {
            var c = CultureInfo.InvariantCulture;
            var parts = new List<string>
            {
                "eq=" + (EqOn ? 1 : 0), "bs=" + (BassOn ? 1 : 0), "bsd=" + BassDb.ToString(c), "bsf=" + BassHz.ToString(c),
                "sp=" + (SpaceOn ? 1 : 0), "spm=" + SpaceMode, "spa=" + SpaceAmount.ToString(c),
            };
            for (int i = 0; i < Eq.Length; i++) parts.Add("e" + i + "=" + Eq[i].ToString(c));
            return string.Join(";", parts.ToArray());
        }

        public static AudioProfile Parse(string text)
        {
            var p = new AudioProfile();
            if (string.IsNullOrEmpty(text)) return p;
            var c = CultureInfo.InvariantCulture;
            foreach (var part in text.Split(';'))
            {
                int i = part.IndexOf('=');
                if (i < 0) continue;
                string k = part.Substring(0, i), s = part.Substring(i + 1);
                float f;
                float.TryParse(s, NumberStyles.Float, c, out f);
                bool b = s == "1";
                switch (k)
                {
                    case "eq": p.EqOn = b; break;
                    case "bs": p.BassOn = b; break;
                    case "bsd": p.BassDb = Clamp(f, 0, 12); break;
                    case "bsf": p.BassHz = Clamp(f, 40, 250); break;
                    case "sp": p.SpaceOn = b; break;
                    case "spm": p.SpaceMode = (int)Clamp(f, 0, SpaceModes.Length - 1); break;
                    case "spa": p.SpaceAmount = Clamp(f, 0, 100); break;
                    default:
                        int band;
                        if (k.Length >= 2 && k[0] == 'e' && int.TryParse(k.Substring(1), out band) && band >= 0 && band < p.Eq.Length)
                            p.Eq[band] = Clamp(f, -12, 12);
                        break;
                }
            }
            return p;
        }

        static float Clamp(float v, float min, float max) { return float.IsNaN(v) ? min : Math.Max(min, Math.Min(max, v)); }

        // ---------- Perfiles de fábrica ----------

        public static readonly string[] BuiltInNames =
        {
            "Default", "Gaming", "Bass Boost", "Music", "Movie", "FPS", "Como G HUB",
            // Preajustes de auriculares de G HUB, con los valores exactos de su archivo data\eq_presets.json.
            "G HUB · Plano", "G HUB · Intensificación de graves", "G HUB · Cinematográfico",
            "G HUB · Comunicaciones", "G HUB · FPS", "G HUB · MOBA",
        };

        public static bool IsBuiltIn(string name)
        {
            return Array.Exists(BuiltInNames, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        }

        public static AudioProfile BuiltIn(string name)
        {
            var p = new AudioProfile { Name = name };
            switch (name)
            {
                case "Default": // sonido original, sin procesar
                    break;
                case "Gaming": // espacio y efectos claros
                    SetEq(p, 1, 1.5f, 0.5f, -0.5f, -1, 0, 1.5f, 2.5f, 1.5f, 0.5f);
                    SetBass(p, 3, 90);
                    SetSpace(p, 0, 50);
                    break;
                case "Bass Boost": // graves profundos
                    SetEq(p, 1.5f, 1, 0, -0.5f, -1, 0, 0, 0.5f, 0.5f, 0);
                    SetBass(p, 8, 100);
                    SetSpace(p, 0, 25);
                    break;
                case "Music": // equilibrado
                    SetEq(p, 1.5f, 1, 0, 0, -0.5f, 0, 0.5f, 1, 1.5f, 1);
                    SetBass(p, 2, 80);
                    SetSpace(p, 2, 35);
                    break;
                case "Movie": // envolvente y profundo
                    SetEq(p, 2, 1.5f, 0.5f, 0, 0, 0.5f, 1, 1, 0.5f, 0);
                    SetBass(p, 5, 80);
                    SetSpace(p, 1, 70);
                    break;
                case "FPS": // pasos y ubicación
                    SetEq(p, -1, 0, 0, -1.5f, -2, 0, 2.5f, 4, 2, 0);
                    SetBass(p, 2, 60);
                    SetSpace(p, 0, 30);
                    break;
                // Solo ecualizador, como en G HUB (sin graves ni envolvente extra).
                case "G HUB · Plano": SetEq(p, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0); break;
                case "G HUB · Intensificación de graves": SetEq(p, 3.6f, 2.64f, 1.68f, 0.96f, 0.96f, 0, 0, 0, 0, 0); break;
                case "G HUB · Cinematográfico": SetEq(p, 3.12f, 2.64f, 1.92f, 1.2f, 1.2f, 1.92f, 1.2f, 0, 0, 0); break;
                case "G HUB · Comunicaciones": SetEq(p, 0, -0.96f, -0.96f, 1.92f, 3.6f, 4.32f, 3.6f, 3.6f, 1.68f, 0.96f); break;
                case "G HUB · FPS": SetEq(p, 0, 0, -0.96f, -1.44f, 3.84f, 4.56f, 3.12f, 3.12f, 1.92f, 0.48f); break;
                case "G HUB · MOBA": SetEq(p, 0, -1.92f, -2.4f, 0, 4.32f, 1.92f, 3.6f, 7.68f, 3.6f, 0); break;
                case "Como G HUB": // lo más parecido a lo que tenías: DTS Headphone:X modo Gaming, EQ plano
                    SetBass(p, 4, 110);
                    SetSpace(p, 0, 60);
                    break;
            }
            return p;
        }

        static void SetEq(AudioProfile p, params float[] g) { p.EqOn = true; Array.Copy(g, p.Eq, Math.Min(g.Length, p.Eq.Length)); }
        static void SetBass(AudioProfile p, float db, float hz) { p.BassOn = true; p.BassDb = db; p.BassHz = hz; }
        static void SetSpace(AudioProfile p, int mode, float amount) { p.SpaceOn = true; p.SpaceMode = mode; p.SpaceAmount = amount; }
    }

    // Ajustes de audio guardados (registro: HKCU\Software\GController\Audio).
    class AudioSettings
    {
        const string Key = @"Software\GController\Audio";

        public bool Enabled = true;                 // interruptor general
        public string RenderId = "";                // dispositivo de salida a procesar (GUID del endpoint)
        public AudioProfile Profile = AudioProfile.BuiltIn("Como G HUB");
        public bool Dirty;                          // el perfil tiene cambios sin guardar

        // Micrófono (filtros que Equalizer APO aplica al micrófono para todas las apps).
        public bool MicOn;
        public string CaptureId = "";
        public float MicGain;                       // -10..+20 dB
        public bool MicHpOn = true;
        public float MicHpHz = 80;                  // 20..300 Hz
        public bool MicEqOn;
        public float[] MicEq = { 0, 0, 0 };         // graves 160 Hz, medios 900 Hz, agudos 4550 Hz: -15..+15 dB

        public static readonly float[] MicEqHz = { 160, 900, 4550 };

        public AudioSettings Clone() { return Parse(Serialize()); }

        public string Serialize()
        {
            var c = CultureInfo.InvariantCulture;
            return string.Join("|", new[]
            {
                "on=" + (Enabled ? 1 : 0), "dev=" + Clean(RenderId), "pn=" + Clean(Profile.Name), "dirty=" + (Dirty ? 1 : 0),
                "mic=" + (MicOn ? 1 : 0), "cap=" + Clean(CaptureId), "mg=" + MicGain.ToString(c),
                "mhp=" + (MicHpOn ? 1 : 0), "mhz=" + MicHpHz.ToString(c), "meq=" + (MicEqOn ? 1 : 0),
                "m0=" + MicEq[0].ToString(c), "m1=" + MicEq[1].ToString(c), "m2=" + MicEq[2].ToString(c),
                "prof=" + Profile.Serialize(),
            });
        }

        static string Clean(string s) { return (s ?? "").Replace("|", "").Replace("=", "-"); }

        public static AudioSettings Parse(string text)
        {
            var a = new AudioSettings();
            if (string.IsNullOrEmpty(text)) return a;
            var c = CultureInfo.InvariantCulture;
            string name = null;
            foreach (var part in text.Split('|'))
            {
                int i = part.IndexOf('=');
                if (i < 0) continue;
                string k = part.Substring(0, i), s = part.Substring(i + 1);
                float f;
                float.TryParse(s, NumberStyles.Float, c, out f);
                bool b = s == "1";
                switch (k)
                {
                    case "on": a.Enabled = b; break;
                    case "dev": a.RenderId = s; break;
                    case "pn": name = s; break;
                    case "dirty": a.Dirty = b; break;
                    case "mic": a.MicOn = b; break;
                    case "cap": a.CaptureId = s; break;
                    case "mg": a.MicGain = Math.Max(-10, Math.Min(20, f)); break;
                    case "mhp": a.MicHpOn = b; break;
                    case "mhz": a.MicHpHz = Math.Max(20, Math.Min(300, f)); break;
                    case "meq": a.MicEqOn = b; break;
                    case "m0": a.MicEq[0] = Math.Max(-15, Math.Min(15, f)); break;
                    case "m1": a.MicEq[1] = Math.Max(-15, Math.Min(15, f)); break;
                    case "m2": a.MicEq[2] = Math.Max(-15, Math.Min(15, f)); break;
                    case "prof": a.Profile = AudioProfile.Parse(s); break;
                }
            }
            if (!string.IsNullOrEmpty(name)) a.Profile.Name = name;
            return a;
        }

        public static AudioSettings Load()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Key))
                    if (k != null && k.GetValue("Current") is string) return Parse((string)k.GetValue("Current"));
            }
            catch (Exception e) { Program.Log(e); }
            return new AudioSettings();
        }

        public void Save()
        {
            try { using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue("Current", Serialize()); }
            catch (Exception e) { Program.Log(e); }
        }

        // ---------- Perfiles propios ----------

        public static List<string> CustomNames()
        {
            var list = new List<string>();
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Key + @"\Profiles"))
                    if (k != null) list.AddRange(k.GetValueNames());
            }
            catch { }
            list.Sort(StringComparer.CurrentCultureIgnoreCase);
            return list;
        }

        public static AudioProfile LoadCustom(string name)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(Key + @"\Profiles"))
                {
                    var p = AudioProfile.Parse(k == null ? null : k.GetValue(name) as string);
                    p.Name = name;
                    return p;
                }
            }
            catch { return new AudioProfile { Name = name }; }
        }

        public static void SaveCustom(AudioProfile p)
        {
            try { using (var k = Registry.CurrentUser.CreateSubKey(Key + @"\Profiles")) k.SetValue(p.Name, p.Serialize()); }
            catch (Exception e) { Program.Log(e); }
        }

        // Tus preajustes personalizados de G HUB (leídos de %LOCALAPPDATA%\LGHUB\settings.db), se agregan una vez.
        public static void SeedGHubCustom()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Key))
                {
                    if (Equals(k.GetValue("GHubPresets"), 1)) return;
                    var have = CustomNames();
                    Action<string, float[]> add = (name, eq) =>
                    {
                        if (have.Exists(n => string.Equals(n, name, StringComparison.CurrentCultureIgnoreCase))) return;
                        var p = new AudioProfile { Name = name, EqOn = true };
                        Array.Copy(eq, p.Eq, 10);
                        SaveCustom(p);
                    };
                    add("To Piola", new float[] { 6, 6, 6, 0, 0, 3, 3, 3, -2, -9 });
                    add("To Piola (modificado)", new float[] { 9, 9, 9, 4, 4, 7, 7, 7, -2, -9 });
                    add("MOO-LOGITECH PRO X WIRELESS ME PRESET :)", new float[] { 5, 4, 3, 5, 5, 5, 4, 3, 5, 6 });
                    k.SetValue("GHubPresets", 1, RegistryValueKind.DWord);
                }
            }
            catch (Exception e) { Program.Log(e); }
        }

        public static void DeleteCustom(string name)
        {
            try { using (var k = Registry.CurrentUser.CreateSubKey(Key + @"\Profiles")) k.DeleteValue(name, false); }
            catch { }
        }
    }

    // Un dispositivo de audio de Windows (endpoint), leído del registro sin abrir el audio.
    class AudioEndpoint
    {
        public string Id = "";          // {guid}
        public string Name = "";        // "Altavoces"
        public string DeviceName = "";  // "Logitech G733 Gaming Headset"
        public bool Capture;
        public bool HasEqApo;           // Equalizer APO está registrado en este dispositivo
        public bool HasEqApoPostMix;    // ... en post-mix (EFX), que es donde trabaja G Controller
        public bool FxDisabled;         // "Mejoras de audio" desactivadas en Windows
        public bool EfxModeMissing;     // el efecto de endpoint no declara el modo por defecto: Windows no lo carga
        public bool CaptureReady;       // micrófono: Equalizer APO está donde Windows lo carga

        // Hay que (re)instalar Equalizer APO en este dispositivo para que G Controller funcione.
        public bool NeedsSetup { get { return Capture ? !CaptureReady : !HasEqApoPostMix || EfxModeMissing; } }
        public int Channels;            // 0 = desconocido
        public int SampleRate;          // 0 = desconocido

        public bool IsG733 { get { return DeviceName.IndexOf("G733", StringComparison.OrdinalIgnoreCase) >= 0; } }
        public string Label { get { return DeviceName.Length > 0 ? Name + " · " + DeviceName : Name; } }

        public string Format
        {
            get
            {
                if (Channels <= 0) return "";
                string ch = Channels == 8 ? "7.1" : Channels == 6 ? "5.1" : Channels == 2 ? "Estéreo" : Channels == 1 ? "Mono" : Channels + " canales";
                return SampleRate > 0 ? ch + " · " + (SampleRate / 1000.0).ToString("0.#", CultureInfo.InvariantCulture) + " kHz" : ch;
            }
        }
    }

    static class Endpoints
    {
        const string Root = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\";
        const string PkName = "{a45c254e-df1c-4efd-8020-67d146a850e0},2";
        const string PkDevice = "{b3f8fa53-0004-438e-9003-51a46e139bfc},6";
        const string PkDisableFx = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5";
        const string PkFormat = "{e4870e26-3cc5-4cd2-ba46-ca0a9a70ed04},0";
        public const string FxKey = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d}";   // ,1 LFX ,2 GFX ,5 SFX ,6 MFX ,7 EFX
        public const string ModesKey = "{d3993a3f-99c2-4402-b5ec-a92a0367664b}"; // ,5/,6/,7 modos de procesamiento de SFX/MFX/EFX
        public const string ModeDefault = "{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}"; // AUDIO_SIGNALPROCESSINGMODE_DEFAULT
        const string PkEfx = FxKey + ",7";
        const string PkEfxModes = ModesKey + ",7";

        public static bool HasDefaultMode(string[] modes)
        {
            if (modes == null) return false;
            foreach (var m in modes) if (string.Equals((m ?? "").Trim(), ModeDefault, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static readonly Dictionary<string, bool> clsidCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        // Dispositivos activos (conectados y habilitados).
        public static List<AudioEndpoint> List(bool capture)
        {
            var list = new List<AudioEndpoint>();
            try
            {
                using (var root = Registry.LocalMachine.OpenSubKey(Root + (capture ? "Capture" : "Render")))
                {
                    if (root == null) return list;
                    foreach (var id in root.GetSubKeyNames())
                    {
                        try
                        {
                            using (var k = root.OpenSubKey(id))
                            {
                                if (k == null) continue;
                                object st = k.GetValue("DeviceState");
                                if (!(st is int) || ((int)st & 0xF) != 1) continue;
                                list.Add(Read(k, id, capture));
                            }
                        }
                        catch { }
                    }
                }
            }
            catch (Exception e) { Program.Log(e); }
            list.Sort((a, b) => b.IsG733.CompareTo(a.IsG733) != 0 ? b.IsG733.CompareTo(a.IsG733) : string.Compare(a.Label, b.Label, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        public static AudioEndpoint Find(string id, bool capture)
        {
            if (string.IsNullOrEmpty(id)) return null;
            return List(capture).Find(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        // Windows a veces vuelve a crear el dispositivo con otro ID (reinstalación de G HUB o del driver, otro puerto USB).
        // El ID guardado deja de existir y la configuración de Equalizer APO ya no coincide con nada: sonido sin procesar.
        // Devuelve el ID a usar: el guardado si sigue activo; si era un G733 (o ya no existe) y hay un G733 activo, ese G733.
        public static string Resolve(string id, bool capture)
        {
            var list = List(capture);
            if (string.IsNullOrEmpty(id)) { var d = Default(capture); return d != null ? d.Id : ""; }
            if (list.Exists(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase))) return id;
            bool exists = false; string oldDevice = "";
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(Root + (capture ? "Capture" : "Render") + "\\" + id))
                {
                    if (k != null)
                    {
                        exists = true;
                        using (var p = k.OpenSubKey("Properties")) if (p != null) oldDevice = p.GetValue(PkDevice) as string ?? "";
                    }
                }
            }
            catch { }
            // Otro dispositivo apagado o desenchufado: se espera a que vuelva.
            if (exists && oldDevice.IndexOf("G733", StringComparison.OrdinalIgnoreCase) < 0) return id;
            var g = list.Find(e => e.IsG733);
            return g != null ? g.Id : id;
        }

        // El G733 si está; si no, el primero de la lista.
        public static AudioEndpoint Default(bool capture)
        {
            var list = List(capture);
            var g = list.Find(e => e.IsG733);
            return g ?? (list.Count > 0 ? list[0] : null);
        }

        static AudioEndpoint Read(RegistryKey k, string id, bool capture)
        {
            var e = new AudioEndpoint { Id = id, Capture = capture };
            using (var p = k.OpenSubKey("Properties"))
            {
                if (p != null)
                {
                    e.Name = p.GetValue(PkName) as string ?? "";
                    e.DeviceName = p.GetValue(PkDevice) as string ?? "";
                    if (Equals(p.GetValue(PkDisableFx), 1)) e.FxDisabled = true;
                    var fmt = p.GetValue(PkFormat) as byte[];
                    // PROPVARIANT (8 bytes) + WAVEFORMATEX: etiqueta, canales, frecuencia.
                    if (fmt != null && fmt.Length >= 16)
                    {
                        e.Channels = BitConverter.ToUInt16(fmt, 10);
                        e.SampleRate = BitConverter.ToInt32(fmt, 12);
                    }
                }
            }
            using (var fx = k.OpenSubKey("FxProperties"))
            {
                if (fx != null)
                {
                    if (Equals(fx.GetValue(PkDisableFx), 1)) e.FxDisabled = true;
                    foreach (var n in fx.GetValueNames())
                    {
                        var v = fx.GetValue(n) as string;
                        if (v == null || v.Length != 38 || v[0] != '{' || !IsEqApoClsid(v)) continue;
                        e.HasEqApo = true;
                        // ,2 = post-mix (Windows 7) y ,7 = efecto de endpoint (Windows 8.1+).
                        if (n.EndsWith("},2") || n.EndsWith("},7")) e.HasEqApoPostMix = true;
                    }
                    // Con el efecto en ,7, Windows solo lo carga si la lista de modos del EFX incluye el modo por defecto.
                    var efx = fx.GetValue(PkEfx) as string;
                    if (efx != null && IsEqApoClsid(efx)) e.EfxModeMissing = !HasDefaultMode(fx.GetValue(PkEfxModes) as string[]);
                    // Micrófono: Equalizer APO trabaja en SFX (,5, con el modo por defecto) o en LFX (,1).
                    var sfx = fx.GetValue(FxKey + ",5") as string;
                    var lfx = fx.GetValue(FxKey + ",1") as string;
                    e.CaptureReady = (sfx != null && IsEqApoClsid(sfx) && HasDefaultMode(fx.GetValue(ModesKey + ",5") as string[])) ||
                                     (lfx != null && IsEqApoClsid(lfx));
                }
            }
            if (e.Name.Length == 0) e.Name = capture ? "Micrófono" : "Salida";
            return e;
        }

        // Un CLSID es de Equalizer APO si su DLL está en la carpeta de Equalizer APO.
        public static bool IsEqApoClsid(string clsid)
        {
            lock (clsidCache)
            {
                bool r;
                if (clsidCache.TryGetValue(clsid, out r)) return r;
                r = false;
                try
                {
                    using (var k = Registry.ClassesRoot.OpenSubKey(@"CLSID\" + clsid + @"\InprocServer32"))
                    {
                        var dll = k == null ? null : k.GetValue(null) as string;
                        r = dll != null && dll.IndexOf("EqualizerAPO", StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
                catch { }
                clsidCache[clsid] = r;
                return r;
            }
        }

        public static void ForgetCache() { lock (clsidCache) clsidCache.Clear(); }
    }

    // Equalizer APO: dónde está, si está conectado con G Controller, y conectar/desconectar.
    static class EqApo
    {
        public const string DownloadUrl = "https://sourceforge.net/projects/equalizerapo/files/latest/download";
        public const string IncludeRel = @"GController\gcontroller.txt";

        static string Reg(string name)
        {
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\EqualizerAPO"))
                    return k == null ? null : k.GetValue(name) as string;
            }
            catch { return null; }
        }

        public static string InstallPath { get { return Reg("InstallPath"); } }
        public static string ConfigPath
        {
            get
            {
                var c = Reg("ConfigPath");
                if (string.IsNullOrEmpty(c) && InstallPath != null) c = Path.Combine(InstallPath, "config");
                return c;
            }
        }

        public static bool Installed
        {
            get
            {
                var p = InstallPath;
                try { return p != null && File.Exists(Path.Combine(p, "EqualizerAPO.dll")); }
                catch { return false; }
            }
        }

        public static string OurDir { get { var c = ConfigPath; return c == null ? null : Path.Combine(c, "GController"); } }
        public static string OurFile { get { var d = OurDir; return d == null ? null : Path.Combine(d, "gcontroller.txt"); } }
        static string MainFile { get { var c = ConfigPath; return c == null ? null : Path.Combine(c, "config.txt"); } }
        const string IncludeLine = "Include: " + IncludeRel;

        static bool IsOurLine(string line)
        {
            var t = line.Trim();
            return string.Equals(t, IncludeLine, StringComparison.OrdinalIgnoreCase) || t.StartsWith("# G Controller", StringComparison.OrdinalIgnoreCase);
        }

        // config.txt incluye nuestro archivo y G Controller puede escribir en su carpeta.
        public static bool Linked
        {
            get
            {
                try
                {
                    var main = MainFile;
                    if (main == null || !File.Exists(main) || !Directory.Exists(OurDir)) return false;
                    bool inc = false;
                    foreach (var l in File.ReadAllLines(main)) if (string.Equals(l.Trim(), IncludeLine, StringComparison.OrdinalIgnoreCase)) inc = true;
                    return inc && CanWrite(OurDir);
                }
                catch { return false; }
            }
        }

        // Hay otras órdenes en config.txt (p. ej. de Peace u otro programa): podría procesarse dos veces.
        public static bool OtherConfig
        {
            get
            {
                try
                {
                    var main = MainFile;
                    if (main == null || !File.Exists(main)) return false;
                    foreach (var l in File.ReadAllLines(main))
                    {
                        var t = l.Trim();
                        if (t.Length == 0 || t.StartsWith("#") || IsOurLine(t)) continue;
                        return true;
                    }
                }
                catch { }
                return false;
            }
        }

        static bool CanWrite(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".gc-probe");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                return true;
            }
            catch { return false; }
        }


        // ----- Se ejecutan en una copia de G Controller con permisos de administrador -----

        // Crea la carpeta de G Controller (escribible por el usuario) y agrega la línea Include a config.txt.
        public static int Link()
        {
            var cfg = ConfigPath;
            if (cfg == null || !Directory.Exists(cfg)) return 2;
            Directory.CreateDirectory(OurDir);
            var ds = Directory.GetAccessControl(OurDir);
            ds.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null),
                FileSystemRights.Modify, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
            Directory.SetAccessControl(OurDir, ds);
            if (!File.Exists(OurFile)) File.WriteAllText(OurFile, "# G Controller\r\n");
            var main = MainFile;
            string text = File.Exists(main) ? File.ReadAllText(main) : "";
            bool has = false;
            foreach (var l in text.Split('\n')) if (string.Equals(l.Trim(), IncludeLine, StringComparison.OrdinalIgnoreCase)) has = true;
            if (!has)
            {
                if (text.Length > 0 && !text.EndsWith("\n")) text += "\r\n";
                text += "# G Controller (no borrar esta linea)\r\n" + IncludeLine + "\r\n";
                File.WriteAllText(main, text);
            }
            return 0;
        }

        // Quita la línea de config.txt y borra la carpeta de G Controller.
        public static int Unlink()
        {
            var main = MainFile;
            if (main != null && File.Exists(main))
            {
                var keep = new List<string>();
                foreach (var l in File.ReadAllLines(main)) if (!IsOurLine(l)) keep.Add(l);
                File.WriteAllLines(main, keep.ToArray());
            }
            var dir = OurDir;
            if (dir != null && Directory.Exists(dir)) Directory.Delete(dir, true);
            return 0;
        }

        // Configuración completa en un paso (para una PC nueva o después de que Windows recree el G733):
        // conecta G Controller con Equalizer APO y lo instala en la salida y en el micrófono elegidos.
        // Hace lo mismo que el selector de Equalizer APO, que puede cerrarse solo cuando el dispositivo quedó con
        // efectos de un programa desinstalado (p. ej. G HUB). Probado en el G733 (salida y micrófono):
        //  · Salida: ,5 (SFX) = pre-mix y ,7 (EFX) = post-mix de Equalizer APO. Micrófono: ,5 (SFX) = pre-mix.
        //  · Se quitan ,1/,2 (LFX/GFX, los reemplaza) y los efectos cuya DLL ya no existe.
        //  · Los efectos originales se guardan en Child APOs y se encadenan solo si su DLL sigue instalada.
        //  · Las listas de modos ({d3993a3f},5/6/7) deben incluir el modo por defecto: sin él Windows no carga nada.
        public static int Setup(string renderId, string captureId)
        {
            int r = Link();
            if (r != 0) return r;
            if (!string.IsNullOrEmpty(renderId) && renderId != "-") { r = RepairEndpoint(renderId, false); if (r != 0) return r; }
            // El micrófono es opcional: si falla no se pierde lo de la salida.
            if (!string.IsNullOrEmpty(captureId) && captureId != "-") try { RepairEndpoint(captureId, true); } catch (Exception e) { Program.Log(e); }
            // Que Windows relea la cadena de efectos sin reiniciar la PC.
            RunWait("net", "stop AudioEndpointBuilder /y");
            RunWait("net", "start Audiosrv");
            return 0;
        }

        // Administradores solo puede escribir valores en FxProperties: la clave se abre con ese permiso y nada más.
        static int RepairEndpoint(string id, bool capture)
        {
            id = "{" + (id ?? "").Trim().Trim('{', '}').ToLowerInvariant() + "}";
            if (id.Length != 38) return 2;
            const string Sfx = "{EACD2258-FCAC-4FF4-B36D-419E924A6D79}", Efx = "{EC1CC9CE-FAED-4822-828A-82A81A6F018F}";
            string P = Endpoints.FxKey, M = Endpoints.ModesKey;
            string path = @"SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\" + (capture ? "Capture" : "Render") + "\\" + id + @"\FxProperties";
            using (var fx = Registry.LocalMachine.OpenSubKey(path, RegistryKeyPermissionCheck.ReadWriteSubTree, RegistryRights.SetValue | RegistryRights.QueryValues))
            {
                if (fx == null) return 3;
                Func<int, string> orig = n => fx.GetValue(P + "," + n) as string;
                Func<string, bool> usable = c => c != null && c.Length == 38 && !Endpoints.IsEqApoClsid(c) && ClsidInstalled(c);

                // Originales (solo la primera vez, como Equalizer APO: "!VALUE" = no existía).
                using (var child = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\EqualizerAPO\Child APOs\" + id))
                {
                    if (child.GetValue("Version") == null)
                    {
                        foreach (int n in new[] { 1, 2, 5, 6, 7 })
                        {
                            var v = orig(n);
                            child.SetValue(P + "," + n, v != null && !Endpoints.IsEqApoClsid(v) ? v : "!VALUE");
                        }
                        child.SetValue("AllowSilentBufferModification", "false");
                        child.SetValue("Version", "2");
                    }
                    string pre = usable(orig(5)) ? orig(5) : usable(orig(1)) ? orig(1) : "";
                    string post = capture ? "" : usable(orig(7)) ? orig(7) : usable(orig(2)) ? orig(2) : "";
                    child.SetValue("PreMixChild", pre);
                    child.SetValue("PostMixChild", post);
                }

                fx.DeleteValue(P + ",1", false);
                fx.DeleteValue(P + ",2", false);
                // Efectos de un programa desinstalado (su DLL ya no existe): Windows no puede armar la cadena.
                foreach (int n in capture ? new[] { 6, 7 } : new[] { 6 })
                {
                    var v = orig(n);
                    if (v != null && !Endpoints.IsEqApoClsid(v) && !ClsidInstalled(v)) { fx.DeleteValue(P + "," + n, false); fx.DeleteValue(M + "," + n, false); }
                }
                fx.SetValue(P + ",5", Sfx, RegistryValueKind.String);
                if (!capture) fx.SetValue(P + ",7", Efx, RegistryValueKind.String);
                foreach (int n in capture ? new[] { 5 } : new[] { 5, 6, 7 })
                {
                    if (n == 6 && fx.GetValue(P + ",6") == null) continue;
                    var modes = new List<string>(fx.GetValue(M + "," + n) as string[] ?? new string[0]);
                    if (!Endpoints.HasDefaultMode(modes.ToArray())) modes.Insert(0, Endpoints.ModeDefault);
                    fx.SetValue(M + "," + n, modes.ToArray(), RegistryValueKind.MultiString);
                }
            }
            return 0;
        }

        static bool ClsidInstalled(string clsid)
        {
            try
            {
                using (var k = Registry.ClassesRoot.OpenSubKey(@"CLSID\" + clsid + @"\InprocServer32"))
                {
                    var dll = k == null ? null : k.GetValue(null) as string;
                    return dll != null && File.Exists(Environment.ExpandEnvironmentVariables(dll));
                }
            }
            catch { return false; }
        }

        static void RunWait(string exe, string args)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true }))
                    if (p != null) p.WaitForExit(30000);
            }
            catch (Exception e) { Program.Log(e); }
        }

        // Lanza G Controller con permisos de administrador (pide confirmación a Windows) y espera.
        public static bool RunElevated(string arg)
        {
            try
            {
                using (var p = Process.Start(new ProcessStartInfo(Application.ExecutablePath, arg) { Verb = "runas", UseShellExecute = true }))
                {
                    if (p == null) return false;
                    p.WaitForExit(60000);
                    return p.HasExited && p.ExitCode == 0;
                }
            }
            catch (System.ComponentModel.Win32Exception) { return false; } // el usuario dijo que no
            catch (Exception e) { Program.Log(e); return false; }
        }
    }

    // Arma y escribe la configuración de Equalizer APO a partir de los ajustes.
    static class AudioApply
    {
        static readonly object gate = new object();
        static string lastText;
        public static readonly int[] Rates = { 44100, 48000, 96000 };

        // Último margen anti-saturación aplicado (dB, negativo) y lo que pedían los filtros, para mostrarlo.
        public static float LastPreamp, LastNeed;

        // Tope del margen: compensar todo lo que suben los filtros apilados dejaba el resto del sonido
        // hasta 30 dB más bajo (medido con el motor de Equalizer APO). Más allá de esto se avisa.
        public const float MaxHeadroom = 12;

        // null si todo bien; si no, el motivo.
        public static string Apply(AudioSettings s)
        {
            lock (gate)
            {
                try
                {
                    if (!EqApo.Installed) return "Equalizer APO no está instalado.";
                    if (!EqApo.Linked) return "Falta conectar Equalizer APO con G Controller.";
                    // Si el aparato está apagado se escribe igual: Equalizer APO lo aplica cuando vuelve.
                    var render = Endpoints.Find(s.RenderId, false) ?? (s.RenderId.Length > 0 ? new AudioEndpoint { Id = s.RenderId } : null);
                    var capture = Endpoints.Find(s.CaptureId, true) ?? (s.CaptureId.Length > 0 ? new AudioEndpoint { Id = s.CaptureId, Capture = true } : null);
                    var wavs = new Dictionary<string, float[][]>();
                    string text = Build(s, render, capture, wavs);
                    string file = EqApo.OurFile;
                    if (text == lastText && File.Exists(file)) return null;

                    // Primero las salas (si hacen falta) y después el archivo que las usa.
                    foreach (var w in wavs)
                        if (w.Value != null) Wav.Write(w.Key, w.Value[0], w.Value[1], RateOf(w.Key));
                    WriteRetry(file, text);
                    lastText = text;
                    Cleanup(wavs.Keys);
                    return null;
                }
                catch (Exception e)
                {
                    Program.Log(e);
                    return "No se pudo aplicar: " + e.Message;
                }
            }
        }

        // Fuerza a reescribir la próxima vez (p. ej. al cambiar el formato del dispositivo).
        public static void Invalidate() { lock (gate) lastText = null; }

        static void WriteRetry(string file, string text)
        {
            for (int i = 0; ; i++)
            {
                try { File.WriteAllText(file, text, new UTF8Encoding(false)); return; }
                catch (IOException) { if (i >= 8) throw; System.Threading.Thread.Sleep(60); }
            }
        }

        static void Cleanup(ICollection<string> keep)
        {
            try
            {
                var set = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase);
                foreach (var f in Directory.GetFiles(EqApo.OurDir, "room_*.wav"))
                    if (!set.Contains(f)) try { File.Delete(f); } catch { }
            }
            catch { }
        }

        static int RateOf(string path)
        {
            var n = Path.GetFileNameWithoutExtension(path);
            int i = n.LastIndexOf('_');
            int r;
            return i >= 0 && int.TryParse(n.Substring(i + 1), out r) ? r : 48000;
        }

        static string F(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        public static string Build(AudioSettings s, AudioEndpoint render, AudioEndpoint capture, Dictionary<string, float[][]> wavs)
        {
            var sb = new StringBuilder();
            sb.Append("# G Controller - generado automaticamente, no editar a mano.\r\n");
            sb.Append("# Perfil: ").Append(s.Profile.Name).Append("\r\n");
            LastPreamp = 0; LastNeed = 0;

            var p = s.Profile;
            if (s.Enabled && render != null && !p.IsFlat)
            {
                sb.Append("Device: ").Append(DeviceWord(render.Id)).Append("\r\n");
                sb.Append("Stage: post-mix\r\n");
                sb.Append("Channel: all\r\n");

                // Margen para que el refuerzo no sature: se baja todo lo que suben los filtros.
                float head = Response.PeakDb(p);
                float roomDb = 0;
                if (p.SpaceActive)
                {
                    var ir = Room.Make(p.SpaceMode, p.SpaceAmount, 48000);
                    roomDb = Room.GainDb(ir);
                }
                float need = Math.Max(0, head) + Math.Max(0, roomDb);
                LastNeed = need;
                float pre = need > 0 ? -(Math.Min(need, MaxHeadroom) + 0.3f) : 0;
                LastPreamp = pre;
                if (pre < 0) sb.Append("Preamp: ").Append(F(pre)).Append(" dB\r\n");

                if (p.SpaceActive) AppendSpace(sb, p, wavs);

                // Graves y ecualizador (filtros IIR: sin latencia).
                bool any = p.BassActive || p.EqActive;
                if (any) sb.Append(p.SpaceActive ? "Channel: 1 2\r\n" : "Channel: all\r\n");
                if (p.BassActive)
                {
                    sb.Append("Filter: ON HP Fc 18 Hz\r\n"); // nada por debajo de lo audible: más margen y graves más limpios
                    sb.Append("Filter: ON LSC Fc ").Append(F(p.BassHz)).Append(" Hz Gain ").Append(F(p.BassDb)).Append(" dB Q 0.71\r\n");
                }
                if (p.EqActive)
                    for (int i = 0; i < AudioProfile.Bands.Length; i++)
                        if (Math.Abs(p.Eq[i]) >= 0.05f)
                            sb.Append("Filter: ON PK Fc ").Append(AudioProfile.Bands[i]).Append(" Hz Gain ").Append(F(p.Eq[i])).Append(" dB Q 1.41\r\n");
                sb.Append("Channel: all\r\n");
            }

            // Micrófono: ganancia, filtro de graves y EQ de voz para todas las apps (Discord, juegos...).
            if (s.Enabled && s.MicOn && capture != null && (s.MicGain != 0 || s.MicHpOn || MicEqActive(s)))
            {
                sb.Append("Device: ").Append(DeviceWord(capture.Id)).Append("\r\n");
                sb.Append("Stage: capture\r\n");
                sb.Append("Channel: all\r\n");
                if (Math.Abs(s.MicGain) >= 0.05f)
                {
                    double f = Math.Pow(10, s.MicGain / 20.0);
                    sb.Append("Copy: 1=").Append(F(f)).Append("*1\r\n");
                    sb.Append("If: inputChannelCount >= 2\r\n");
                    sb.Append("Copy: 2=").Append(F(f)).Append("*2\r\n");
                    sb.Append("EndIf:\r\n");
                }
                if (s.MicHpOn) sb.Append("Filter: ON HPQ Fc ").Append(F(s.MicHpHz)).Append(" Hz Q 0.71\r\n");
                if (MicEqActive(s))
                {
                    if (Math.Abs(s.MicEq[0]) >= 0.05f) sb.Append("Filter: ON LSC Fc 160 Hz Gain ").Append(F(s.MicEq[0])).Append(" dB Q 0.71\r\n");
                    if (Math.Abs(s.MicEq[1]) >= 0.05f) sb.Append("Filter: ON PK Fc 900 Hz Gain ").Append(F(s.MicEq[1])).Append(" dB Q 1\r\n");
                    if (Math.Abs(s.MicEq[2]) >= 0.05f) sb.Append("Filter: ON HSC Fc 4550 Hz Gain ").Append(F(s.MicEq[2])).Append(" dB Q 0.71\r\n");
                }
            }
            return sb.ToString();
        }

        // Equalizer APO compara palabras completas contra "Nombre Conexión {guid}": el GUID va con llaves.
        // (Sin llaves no coincide y no se aplica nada: era la causa del sonido plano.)
        public static string DeviceWord(string id)
        {
            id = (id ?? "").Trim().Trim('{', '}').ToLowerInvariant();
            return "{" + id + "}";
        }

        public static bool MicEqActive(AudioSettings s)
        {
            return s.MicEqOn && (Math.Abs(s.MicEq[0]) >= 0.05f || Math.Abs(s.MicEq[1]) >= 0.05f || Math.Abs(s.MicEq[2]) >= 0.05f);
        }

        // Espacio virtual.
        // 1) Si el dispositivo es 7.1 o 5.1, cada canal se lleva a los dos oídos con diferencias de
        //    nivel, tiempo y tono según de dónde viene (adelante, costado, atrás), y todo queda en L/R.
        // 2) En estéreo (y después del paso 1) se trabaja en Medio/Lados: se reduce la separación en graves
        //    como pasa con parlantes reales, se agrega una sala corta y se ajusta la amplitud.
        static void AppendSpace(StringBuilder sb, AudioProfile p, Dictionary<string, float[][]> wavs)
        {
            float a = p.SpaceAmount / 100f;
            double front = 0.5 * a, side = 0.35 * a, rear = 0.45 * a;

            sb.Append("If: outputChannelCount == 8\r\n");
            sb.Append("Preamp: -3 dB\r\n");
            sb.Append("Channel: 5 6\r\n");                                    // traseros: menos brillo, como detrás de la oreja
            sb.Append("Filter: ON HSC Fc 3000 Hz Gain ").Append(F(-4 * a)).Append(" dB Q 0.71\r\n");
            sb.Append("Filter: ON PK Fc 8000 Hz Gain ").Append(F(-3 * a)).Append(" dB Q 2\r\n");
            sb.Append("Copy: 3=3+4\r\n");                                     // centro + LFE (el canal 4 queda libre)
            sb.Append("Copy: 4=").Append(F(front)).Append("*1+").Append(F(rear)).Append("*5+").Append(F(side)).Append("*7\r\n"); // izquierdos al oído derecho
            sb.Append("Copy: 1=1+5+7\r\n");                                   // izquierdos al oído izquierdo
            sb.Append("Copy: 5=").Append(F(front)).Append("*2+").Append(F(rear)).Append("*6+").Append(F(side)).Append("*8\r\n"); // derechos al oído izquierdo
            sb.Append("Copy: 2=2+6+8\r\n");                                   // derechos al oído derecho
            AppendCross(sb, a);
            sb.Append("Copy: 1=1+5+0.707*3\r\n");
            sb.Append("Copy: 2=2+4+0.707*3\r\n");
            sb.Append("Copy: 3=0.0 4=0.0 5=0.0 6=0.0 7=0.0 8=0.0\r\n");
            sb.Append("ElseIf: outputChannelCount == 6\r\n");
            sb.Append("Preamp: -2 dB\r\n");
            sb.Append("Channel: 5 6\r\n");
            sb.Append("Filter: ON HSC Fc 3000 Hz Gain ").Append(F(-3 * a)).Append(" dB Q 0.71\r\n");
            sb.Append("Copy: 3=3+4\r\n");
            sb.Append("Copy: 4=").Append(F(front)).Append("*1+").Append(F(rear)).Append("*5\r\n");
            sb.Append("Copy: 1=1+5\r\n");
            sb.Append("Copy: 5=").Append(F(front)).Append("*2+").Append(F(rear)).Append("*6\r\n");
            sb.Append("Copy: 2=2+6\r\n");
            AppendCross(sb, a);
            sb.Append("Copy: 1=1+5+0.707*3\r\n");
            sb.Append("Copy: 2=2+4+0.707*3\r\n");
            sb.Append("Copy: 3=0.0 4=0.0 5=0.0 6=0.0\r\n");
            sb.Append("EndIf:\r\n");

            // Medio/Lados sobre L/R (canales 1 y 2). Cada Copy tiene un solo destino: el orden es seguro.
            float shadow = (p.SpaceMode == 0 ? 6f : p.SpaceMode == 1 ? 4f : 3f) * a;
            float width = 1f + (p.SpaceMode == 0 ? 0.1f : p.SpaceMode == 1 ? 0.25f : 0.15f) * a;
            sb.Append("If: outputChannelCount >= 2\r\n");
            sb.Append("Copy: 1=1+2\r\n");                 // 1 = L+R
            sb.Append("Copy: 2=0.5*1+-1.0*2\r\n");        // 2 = (L-R)/2 = lados
            sb.Append("Copy: 1=0.5*1\r\n");               // 1 = (L+R)/2 = medio
            sb.Append("Channel: 2\r\n");
            sb.Append("Filter: ON LSC Fc 700 Hz Gain ").Append(F(-shadow)).Append(" dB Q 0.71\r\n");
            sb.Append("Channel: 1 2\r\n");
            sb.Append("EndIf:\r\n");

            // Sala: una respuesta al impulso por frecuencia de muestreo (Equalizer APO exige la misma).
            bool first = true;
            foreach (int rate in Rates)
            {
                string name = Room.FileName(p.SpaceMode, p.SpaceAmount, rate);
                string path = Path.Combine(EqApo.OurDir, name);
                if (!wavs.ContainsKey(path)) wavs[path] = File.Exists(path) ? null : Room.Make(p.SpaceMode, p.SpaceAmount, rate);
                sb.Append(first ? "If: " : "ElseIf: ").Append("sampleRate == ").Append(rate).Append(" and outputChannelCount >= 2\r\n");
                sb.Append("Channel: 1 2\r\n");
                sb.Append("Convolution: ").Append(name).Append("\r\n");
                first = false;
            }
            sb.Append("EndIf:\r\n");

            sb.Append("If: outputChannelCount >= 2\r\n");
            sb.Append("Copy: 1=1+").Append(F(width)).Append("*2\r\n");          // L = medio + lados
            sb.Append("Copy: 2=1+").Append(F(-2 * width)).Append("*2\r\n");     // R = L - 2*lados = medio - lados
            sb.Append("EndIf:\r\n");
            sb.Append("Channel: all\r\n");
        }

        // Lo que llega al oído opuesto: más apagado (sombra de la cabeza) y un poco más tarde.
        static void AppendCross(StringBuilder sb, float a)
        {
            sb.Append("Channel: 4 5\r\n");
            sb.Append("Filter: ON HSC Fc 1200 Hz Gain ").Append(F(-8 * Math.Max(0.3f, a))).Append(" dB Q 0.71\r\n");
            sb.Append("Delay: 0.3 ms\r\n");
        }
    }

    // Respuesta en frecuencia de graves + ecualizador (fórmulas RBJ, las mismas que usa Equalizer APO).
    static class Response
    {
        public static float PeakDb(AudioProfile p)
        {
            const double fs = 48000;
            double peak = double.NegativeInfinity;
            var filters = new List<double[]>();
            if (p.BassActive)
            {
                filters.Add(HighPass(18, 0.707, fs));
                filters.Add(LowShelf(p.BassHz, p.BassDb, 0.71, fs));
            }
            if (p.EqActive)
                for (int i = 0; i < AudioProfile.Bands.Length; i++)
                    if (Math.Abs(p.Eq[i]) >= 0.05f) filters.Add(Peak(AudioProfile.Bands[i], p.Eq[i], 1.41, fs));
            if (filters.Count == 0) return 0;
            for (int n = 0; n < 240; n++)
            {
                double f = 20 * Math.Pow(1000, n / 239.0); // 20 Hz .. 20 kHz
                double db = 0;
                foreach (var c in filters) db += MagDb(c, f, fs);
                peak = Math.Max(peak, db);
            }
            return (float)peak;
        }

        // Coeficientes normalizados {b0, b1, b2, a1, a2}.
        static double[] Norm(double b0, double b1, double b2, double a0, double a1, double a2)
        {
            return new[] { b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0 };
        }

        static double[] Peak(double f0, double db, double q, double fs)
        {
            double A = Math.Pow(10, db / 40), w = 2 * Math.PI * f0 / fs, al = Math.Sin(w) / (2 * q), c = Math.Cos(w);
            return Norm(1 + al * A, -2 * c, 1 - al * A, 1 + al / A, -2 * c, 1 - al / A);
        }

        static double[] LowShelf(double f0, double db, double q, double fs)
        {
            double A = Math.Pow(10, db / 40), w = 2 * Math.PI * f0 / fs, al = Math.Sin(w) / (2 * q), c = Math.Cos(w), s = 2 * Math.Sqrt(A) * al;
            return Norm(A * ((A + 1) - (A - 1) * c + s), 2 * A * ((A - 1) - (A + 1) * c), A * ((A + 1) - (A - 1) * c - s),
                        (A + 1) + (A - 1) * c + s, -2 * ((A - 1) + (A + 1) * c), (A + 1) + (A - 1) * c - s);
        }

        static double[] HighPass(double f0, double q, double fs)
        {
            double w = 2 * Math.PI * f0 / fs, al = Math.Sin(w) / (2 * q), c = Math.Cos(w);
            return Norm((1 + c) / 2, -(1 + c), (1 + c) / 2, 1 + al, -2 * c, 1 - al);
        }

        static double MagDb(double[] k, double f, double fs)
        {
            double w = 2 * Math.PI * f / fs;
            double c1 = Math.Cos(w), s1 = Math.Sin(w), c2 = Math.Cos(2 * w), s2 = Math.Sin(2 * w);
            double nr = k[0] + k[1] * c1 + k[2] * c2, ni = -(k[1] * s1 + k[2] * s2);
            double dr = 1 + k[3] * c1 + k[4] * c2, di = -(k[3] * s1 + k[4] * s2);
            double num = nr * nr + ni * ni, den = dr * dr + di * di;
            return 10 * Math.Log10(Math.Max(1e-12, num) / Math.Max(1e-12, den));
        }
    }

    // Sala virtual corta: sonido directo + primeras reflexiones + una cola breve.
    // Canal 1 = medio, canal 2 = lados (con reflexiones distintas: da amplitud sin cambiar el centro).
    static class Room
    {
        // 2: reflexiones del centro más suaves (la v1 coloreaba hasta 9 dB, medido).
        // 3: sala seca. La v2 dejaba una cola de -15 dB entre 30 y 100 ms (medido con el motor): se oía como eco.
        const int Version = 3;

        public static string FileName(int mode, float amount, int rate)
        {
            return "room_v" + Version + "_" + mode + "_" + (int)Math.Round(amount) + "_" + rate + ".wav";
        }

        // Parámetros por modo: tiempo de reverberación (s), nivel de reflexiones, nivel de la cola.
        static void Params(int mode, out double rt60, out double early, out double tail, out double[] times)
        {
            switch (mode)
            {
                // Solo reflexiones tempranas (dan sensación de afuera de la cabeza) y una cola mínima:
                // más de ~10 ms de reflexiones fuertes se percibe como eco, sobre todo en juegos con HRTF propio.
                case 1: // Entretenimiento: algo más de sala
                    rt60 = 0.14; early = 0.18; tail = 0.025;
                    times = new[] { 2.1, 4.2, 6.9, 10.1 };
                    break;
                case 2: // Música
                    rt60 = 0.10; early = 0.15; tail = 0.018;
                    times = new[] { 1.7, 3.4, 5.6, 8.0 };
                    break;
                default: // Gaming: casi seca, para no tapar pasos ni disparos
                    rt60 = 0.07; early = 0.12; tail = 0.010;
                    times = new[] { 1.3, 2.6, 4.1 };
                    break;
            }
        }

        public static float[][] Make(int mode, float amount, int rate)
        {
            double rt60, early, tail;
            double[] times;
            Params(mode, out rt60, out early, out tail, out times);
            double a = Math.Max(0, Math.Min(1, amount / 100.0));
            int len = (int)(rate * Math.Min(0.6, rt60 + 0.05));
            var mid = new float[len];
            var sides = new float[len];
            mid[0] = 1;
            sides[0] = 1;
            for (int i = 0; i < times.Length; i++)
            {
                double g = early * a * Math.Pow(0.72, i);
                // El centro (voces, pasos) casi sin reflexiones: con más, el sonido se colorea (medido con el motor).
                AddTap(mid, times[i] * rate / 1000.0, (i % 2 == 0 ? 1 : -1) * g * 0.2);
                AddTap(sides, (times[i] + 0.37 + 0.21 * i) * rate / 1000.0, (i % 3 == 0 ? -1 : 1) * g * 1.1);
            }
            // Cola: ruido corto que se apaga, solo en los lados (el centro queda seco: voces y pasos nítidos).
            var rnd = new Random(1337 + mode);
            int start = (int)(rate * 0.005);
            double k = Math.Log(1000) / (rt60 * rate); // -60 dB en rt60
            double lp = 0, cut = Math.Exp(-2 * Math.PI * 6000.0 / rate);
            for (int n = start; n < len; n++)
            {
                double env = Math.Exp(-k * (n - start)) * Math.Min(1, (n - start) / (rate * 0.008)) * tail * a;
                lp = (1 - cut) * (rnd.NextDouble() * 2 - 1) + cut * lp;
                sides[n] += (float)(lp * env * 0.35);
            }
            // Fundido final para que no termine de golpe.
            int fade = Math.Min(len / 4, rate / 50);
            for (int n = 0; n < fade; n++)
            {
                float f = n / (float)fade;
                mid[len - 1 - n] *= f;
                sides[len - 1 - n] *= f;
            }
            return new[] { mid, sides };
        }

        // Una reflexión entre dos muestras, un poco suavizada.
        static void AddTap(float[] ir, double pos, double gain)
        {
            int i = (int)pos;
            double frac = pos - i;
            if (i + 2 >= ir.Length || i < 1) return;
            ir[i - 1] += (float)(gain * 0.15 * (1 - frac));
            ir[i] += (float)(gain * 0.7 * (1 - frac) + gain * 0.15 * frac);
            ir[i + 1] += (float)(gain * 0.7 * frac + gain * 0.15 * (1 - frac));
            ir[i + 2] += (float)(gain * 0.15 * frac);
        }

        // Cuánto sube el nivel la sala (energía del canal medio), en dB.
        public static float GainDb(float[][] ir)
        {
            double e = 0;
            foreach (var v in ir[0]) e += v * v;
            return (float)(10 * Math.Log10(Math.Max(1e-9, e)));
        }
    }

    // Comprobación real: pasa tonos de prueba por el motor de Equalizer APO (Benchmark.exe, que viene con
    // Equalizer APO y usa la misma DLL y la misma configuración que Windows) haciéndose pasar por el
    // dispositivo elegido, y mide cuánto cambia cada tono. Así se sabe si la configuración coincide con el
    // dispositivo, si tiene errores y si los filtros hacen algo, sin suponerlo.
    class AudioCheckResult
    {
        public bool Installed, DeviceFound, IsG733, Registered, PostMix, ModeMissing, FxDisabled, Linked, Ran, Matched, Expected;
        public string Device = "", Error, Detail = "";
        public float[] Gains;       // dB en 60 Hz, 1 kHz y 8 kHz (null si no se midió)
        public bool Verified { get { return Ran && Matched && Error == null; } }

        // true si el motor de verdad cambia el sonido (o no tiene que cambiarlo).
        public bool Working
        {
            get
            {
                if (!Installed || !Registered || !PostMix || !Linked || FxDisabled || !Verified) return false;
                if (!Expected) return true;
                return Gains != null && Array.Exists(Gains, g => Math.Abs(g) >= 0.5f);
            }
        }

        public static readonly int[] Tones = { 60, 1000, 8000 };

        public string Gain(int i)
        {
            return (Tones[i] >= 1000 ? Tones[i] / 1000 + " kHz " : Tones[i] + " Hz ") + (Gains[i] >= 0 ? "+" : "") + Gains[i].ToString("0.0") + " dB";
        }

        public string Report()
        {
            var sb = new StringBuilder();
            Func<bool, string> ok = b => b ? "✔ " : "✘ ";
            sb.AppendLine(ok(Installed) + "Equalizer APO instalado");
            sb.AppendLine(ok(DeviceFound) + "Dispositivo: " + (DeviceFound ? Device : "no conectado o no elegido") + (DeviceFound && !IsG733 ? " (no es el G733)" : ""));
            sb.AppendLine(ok(Registered && PostMix) + "Equalizer APO registrado en post-mix del dispositivo" +
                (ModeMissing ? " (Windows no lo carga: falta el modo de procesamiento por defecto; usá «Reparar»)" : Registered && !PostMix ? " (solo en pre-mix)" : ""));
            sb.AppendLine(ok(!FxDisabled) + "Mejoras de audio de Windows activadas");
            sb.AppendLine(ok(Linked) + "config.txt incluye la configuración de G Controller");
            sb.AppendLine(ok(Ran && Matched) + "El motor carga la configuración para este dispositivo" + (Ran ? "" : " (no se pudo probar)"));
            if (Error != null) sb.AppendLine("✘ Error del motor: " + Error);
            if (Gains != null)
            {
                sb.Append(Expected ? (Working ? "✔ " : "✘ ") : "• ").Append("Medido en el motor: ");
                for (int i = 0; i < Tones.Length; i++) sb.Append(i > 0 ? " · " : "").Append(Gain(i));
                sb.AppendLine(Expected ? "" : "  (sin efectos: sonido original)");
            }
            if (Detail.Length > 0) sb.AppendLine(Detail);
            sb.Append("El motor que corre dentro de Windows (audiodg) no deja leer su estado sin permisos de administrador; ");
            sb.Append("si todo lo de arriba está bien, Windows lo carga al reproducir.");
            return sb.ToString();
        }
    }

    static class AudioCheck
    {
        static readonly object gate = new object();

        public static AudioCheckResult Run(AudioSettings s)
        {
            lock (gate)
            {
                var r = new AudioCheckResult();
                try { Check(s, r); }
                catch (Exception e) { Program.Log(e); r.Error = e.Message; }
                return r;
            }
        }

        static void Check(AudioSettings s, AudioCheckResult r)
        {
            r.Installed = EqApo.Installed;
            if (!r.Installed) return;
            Endpoints.ForgetCache();
            var ep = Endpoints.Find(s.RenderId, false);
            r.DeviceFound = ep != null;
            if (ep != null)
            {
                r.Device = ep.Label + (ep.Format.Length > 0 ? " · " + ep.Format : "");
                r.IsG733 = ep.IsG733;
                r.Registered = ep.HasEqApo;
                r.PostMix = ep.HasEqApoPostMix && !ep.EfxModeMissing;
                r.ModeMissing = ep.EfxModeMissing;
                r.FxDisabled = ep.FxDisabled;
            }
            r.Linked = EqApo.Linked;
            r.Expected = s.Enabled && !s.Profile.IsFlat;
            if (!r.Linked || s.RenderId.Length == 0) return;

            string bench = Path.Combine(EqApo.InstallPath, "Benchmark.exe");
            if (!File.Exists(bench)) { r.Detail = "Falta Benchmark.exe de Equalizer APO: no se puede medir."; return; }

            int ch = ep != null && ep.Channels >= 1 && ep.Channels <= 8 ? ep.Channels : 2;
            int rate = ep != null && ep.SampleRate >= 8000 ? ep.SampleRate : 48000;
            string dir = Path.Combine(Path.GetTempPath(), "GController");
            Directory.CreateDirectory(dir);
            string input = Path.Combine(dir, "prueba.wav"), output = Path.Combine(dir, "prueba-salida.wav");
            const float amp = 0.05f; // bajo, para que ningún refuerzo sature la medición
            int seg = rate * 2 / 5;
            WriteTones(input, ch, rate, seg, amp);
            try { File.Delete(output); } catch { }

            string word = AudioApply.DeviceWord(s.RenderId);
            var psi = new ProcessStartInfo(bench, "-i \"" + input + "\" -o \"" + output + "\" --guid \"" + word + "\" -v --nopause")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                WorkingDirectory = dir,
            };
            string text;
            using (var proc = Process.Start(psi))
            {
                var err = proc.StandardError.ReadToEndAsync();
                text = proc.StandardOutput.ReadToEnd();
                if (!proc.WaitForExit(20000)) { try { proc.Kill(); } catch { } r.Detail = "La prueba del motor tardó demasiado."; return; }
                text += err.Result;
            }
            r.Ran = File.Exists(output);
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.StartsWith("(TRACE) Matching pattern") && line.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0) r.Matched = true;
                if (r.Error == null && (line.StartsWith("(ERROR)") || line.StartsWith("(WARNING)"))) r.Error = line.Substring(line.IndexOf(')') + 1).Trim();
            }
            // Sin efectos el archivo no tiene línea Device: no hay nada que coincidir.
            if (!r.Expected && !(s.Enabled && s.MicOn)) r.Matched = true;
            if (!r.Ran) { r.Detail = "El motor no generó el audio de prueba."; return; }
            r.Gains = Measure(output, seg, amp);
            if (r.Gains == null) r.Detail = "No se pudo leer el audio de prueba.";
        }

        static void WriteTones(string path, int ch, int rate, int seg, float amp)
        {
            int n = seg * AudioCheckResult.Tones.Length;
            using (var w = new BinaryWriter(File.Create(path)))
            {
                int data = n * ch * 4;
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + data); w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)3); w.Write((short)ch);
                w.Write(rate); w.Write(rate * ch * 4); w.Write((short)(ch * 4)); w.Write((short)32);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(data);
                for (int t = 0; t < AudioCheckResult.Tones.Length; t++)
                    for (int i = 0; i < seg; i++)
                    {
                        float v = (float)(amp * Math.Sin(2 * Math.PI * AudioCheckResult.Tones[t] * i / rate));
                        for (int c = 0; c < ch; c++) w.Write(c < 2 ? v : 0f); // tono en izquierda y derecha
                    }
            }
        }

        // Nivel de cada tono en la salida (canales 1 y 2), comparado con la entrada, en dB.
        static float[] Measure(string path, int seg, float amp)
        {
            byte[] b = File.ReadAllBytes(path);
            int pos = 12, ch = 0, bits = 0, tag = 0, dataAt = -1, dataLen = 0;
            while (pos + 8 <= b.Length)
            {
                string id = Encoding.ASCII.GetString(b, pos, 4);
                int size = BitConverter.ToInt32(b, pos + 4);
                if (id == "fmt ") { tag = BitConverter.ToUInt16(b, pos + 8); ch = BitConverter.ToUInt16(b, pos + 10); bits = BitConverter.ToUInt16(b, pos + 22); }
                if (id == "data") { dataAt = pos + 8; dataLen = Math.Min(size, b.Length - dataAt); break; }
                pos += 8 + size + (size & 1);
            }
            if (dataAt < 0 || ch < 1 || bits < 16) return null;
            bool flt = bits == 32 && (tag == 3 || tag == 0xFFFE);
            int bytes = bits / 8, frames = dataLen / (bytes * ch);
            var gains = new float[AudioCheckResult.Tones.Length];
            double refRms = amp / Math.Sqrt(2);
            for (int t = 0; t < gains.Length; t++)
            {
                int a = t * seg + seg / 4, z = Math.Min(frames, t * seg + seg * 3 / 4);
                double sum = 0; int count = 0;
                for (int i = a; i < z; i++)
                    for (int c = 0; c < Math.Min(2, ch); c++)
                    {
                        int at = dataAt + (i * ch + c) * bytes;
                        double v = flt ? BitConverter.ToSingle(b, at) : bits == 16 ? BitConverter.ToInt16(b, at) / 32768.0 : 0;
                        sum += v * v; count++;
                    }
                if (count == 0) return null;
                gains[t] = (float)(20 * Math.Log10(Math.Max(1e-9, Math.Sqrt(sum / count)) / refRms));
            }
            return gains;
        }
    }

    // WAV de 32 bits en coma flotante, estéreo.
    static class Wav
    {
        public static void Write(string path, float[] l, float[] r, int rate)
        {
            int n = Math.Min(l.Length, r.Length);
            string tmp = path + ".tmp";
            using (var w = new BinaryWriter(File.Create(tmp)))
            {
                int data = n * 2 * 4;
                w.Write(Encoding.ASCII.GetBytes("RIFF"));
                w.Write(36 + data);
                w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt "));
                w.Write(16);
                w.Write((short)3);          // IEEE float
                w.Write((short)2);
                w.Write(rate);
                w.Write(rate * 2 * 4);
                w.Write((short)(2 * 4));
                w.Write((short)32);
                w.Write(Encoding.ASCII.GetBytes("data"));
                w.Write(data);
                for (int i = 0; i < n; i++) { w.Write(l[i]); w.Write(r[i]); }
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }
    }
}
