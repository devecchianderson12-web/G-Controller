using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GControl
{
    // Sección AUDIO: ecualizador, graves, envolvente, perfiles y micrófono para todo Windows (motor: Equalizer APO).
    partial class MainForm
    {
        static readonly Color Warn = Color.FromArgb(240, 180, 50), Good = Color.FromArgb(90, 200, 120), Bad = Color.FromArgb(240, 90, 90);

        AudioSettings aud = AudioSettings.Load();
        readonly Panel audioPage = new Panel();
        readonly System.Windows.Forms.Timer audioTimer = new System.Windows.Forms.Timer { Interval = 250 };
        readonly object audioLock = new object();
        int audioSeq;
        string audioError;
        Action audioChanged; // refresca estado e indicadores si la página está abierta

        // Al abrir la app: elegir el G733 si no hay nada elegido y reescribir la configuración.
        void InitAudio()
        {
            ResolveAudioDevices();
            AudioSettings.SeedGHubCustom();
            audioPage.AutoScroll = true;
            audioPage.Resize += (s, e) => CenterAudio();
            audioTimer.Tick += (s, e) => { audioTimer.Stop(); FlushAudio(); };
            // Se conectó o cambió un dispositivo: esperar a que Windows termine de crearlo y revisar.
            deviceTimer.Tick += (s, e) =>
            {
                deviceTimer.Stop();
                Endpoints.ForgetCache();
                if (ResolveAudioDevices()) { AudioApply.Invalidate(); FlushAudio(); if (audioPage.Visible) OpenAudio(); }
            };
            if (!snapping) FlushAudio();
        }

        // Los cambios se juntan 250 ms y se escriben en segundo plano (gana siempre el último).
        void ApplyAudio()
        {
            audioTimer.Stop();
            audioTimer.Start();
        }

        readonly System.Windows.Forms.Timer deviceTimer = new System.Windows.Forms.Timer { Interval = 2000 };

        // Si el dispositivo guardado ya no existe (Windows le dio otro ID), pasar al G733 que lo reemplaza.
        bool ResolveAudioDevices()
        {
            try
            {
                string r = Endpoints.Resolve(aud.RenderId, false), c = Endpoints.Resolve(aud.CaptureId, true);
                bool changed = !string.Equals(r, aud.RenderId, StringComparison.OrdinalIgnoreCase) || !string.Equals(c, aud.CaptureId, StringComparison.OrdinalIgnoreCase);
                aud.RenderId = r; aud.CaptureId = c;
                return changed;
            }
            catch (Exception e) { Program.Log(e); return false; }
        }

        // Llamado desde WndProc con WM_DEVICECHANGE.
        void AudioDevicesChanged() { deviceTimer.Stop(); deviceTimer.Start(); }

        void FlushAudio()
        {
            ResolveAudioDevices();
            aud.Save();
            var snap = aud.Clone();
            int seq = ++audioSeq;
            Bg(() =>
            {
                string err;
                AudioCheckResult check;
                lock (audioLock)
                {
                    if (seq != audioSeq) return;
                    err = AudioApply.Apply(snap);
                    // Comprobar con el motor real lo que quedó escrito (no alcanza con "conectado").
                    check = seq == audioSeq ? AudioCheck.Run(snap) : null;
                }
                Ui(() =>
                {
                    audioError = err;
                    if (check != null) audioCheck = check;
                    if (audioChanged != null) audioChanged();
                });
            });
        }

        AudioCheckResult audioCheck; // última comprobación con el motor (null = todavía no)

        void CenterAudio()
        {
            if (audioPage.Controls.Count == 0) return;
            var r = audioPage.Controls[0];
            int x = Math.Max(0, (audioPage.ClientSize.Width - r.Width) / 2);
            r.Location = new Point(x + audioPage.AutoScrollPosition.X, audioPage.AutoScrollPosition.Y);
        }

        static void OpenShell(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception e) { Program.Log(e); }
        }

        string ProfileTitle() { return aud.Profile.Name + (aud.Dirty ? "  · modificado" : ""); }

        string ActiveEffects()
        {
            if (!aud.Enabled) return "Procesado apagado: sonido original.";
            var p = aud.Profile;
            var parts = new List<string>();
            if (p.EqActive) parts.Add("Ecualizador");
            if (p.BassActive) parts.Add("Graves +" + p.BassDb.ToString("0.#") + " dB");
            if (p.SpaceActive) parts.Add("Envolvente " + AudioProfile.SpaceModes[p.SpaceMode] + " " + (int)p.SpaceAmount + "%");
            if (aud.MicOn) parts.Add("Filtros de micrófono");
            if (parts.Count == 0) return "Sin efectos: sonido original.";
            string s = "Activo: " + string.Join("  ·  ", parts.ToArray());
            float peak = Response.PeakDb(p);
            if (peak > AudioApply.MaxHeadroom) s += "  ·  Anti-saturación −" + (AudioApply.MaxHeadroom + 0.3f).ToString("0.#") + " dB (máx.; con tanto refuerzo puede saturar)";
            else if (peak > 0) s += "  ·  Anti-saturación −" + (peak + 0.3f).ToString("0.#") + " dB";
            return s;
        }

        void OpenAudio()
        {
            audioPage.SuspendLayout();
            var old = new Control[audioPage.Controls.Count];
            audioPage.Controls.CopyTo(old, 0);
            audioPage.Controls.Clear();
            foreach (var c in old) c.Dispose();
            audioChanged = null;

            const int W = 1004;
            var root = new Panel { Location = new Point(0, 0), Size = new Size(W, 820), BackColor = Theme.Back };
            audioPage.Controls.Add(root);

            var refreshers = new List<Action>();
            bool loading = true;
            Label title = null, effects = null;
            Action changed = () =>
            {
                if (loading) return;
                aud.Dirty = true;
                ApplyAudio();
                title.Text = ProfileTitle();
                effects.Text = ActiveEffects();
            };

            // ----- Encabezado: título e interruptor general -----
            root.Controls.Add(new Label { Text = "Audio", Font = h1, ForeColor = Theme.Text, AutoSize = true, Location = new Point(36, 16), BackColor = Theme.Back });
            var master = new Toggle { Label = "Procesado de audio", Width = 230, Location = new Point(W - 36 - 230, 22) };
            master.Changed += (s, e) =>
            {
                if (loading) return;
                aud.Enabled = master.On;
                ApplyAudio();
                effects.Text = ActiveEffects();
            };
            refreshers.Add(() => master.On = aud.Enabled);
            root.Controls.Add(master);

            // ----- Estado del motor -----
            var stateCard = new CardPanel { Location = new Point(36, 68), Size = new Size(W - 72, 66) };
            root.Controls.Add(stateCard);
            var stateText = new Label { AutoSize = false, Location = new Point(16, 4), Size = new Size(stateCard.Width - 16 - 16 - 370, 58), TextAlign = ContentAlignment.MiddleLeft, BackColor = Theme.Card, Font = Theme.Ui(9f) };
            var btnA = new FlatButton { Filled = true, Size = new Size(200, 32), Location = new Point(stateCard.Width - 16 - 200, 17) };
            var btnB = new FlatButton { Size = new Size(160, 32), Location = new Point(stateCard.Width - 16 - 200 - 8 - 160, 17) };
            // "Configurar" siempre a mano (aunque todo funcione): reinstalar es seguro y se puede repetir.
            var btnC = new FlatButton { Text = "Configurar", Size = new Size(120, 32), Location = new Point(btnB.Left - 8 - 120, 17) };
            stateCard.Controls.AddRange(new Control[] { stateText, btnA, btnB, btnC });
            Action actA = null, actB = null, actC = null;
            btnA.Click += (s, e) => { if (actA != null) actA(); };
            btnB.Click += (s, e) => { if (actB != null) actB(); };
            btnC.Click += (s, e) => { if (actC != null) actC(); };

            Action updateStatus = null;
            // Diagnóstico completo: vuelve a escribir, prueba con el motor y muestra cada punto.
            Action runDiagnosis = () =>
            {
                btnA.Enabled = btnB.Enabled = btnC.Enabled = false;
                stateText.Text = "Comprobando con el motor de Equalizer APO…";
                stateText.ForeColor = Theme.Dim;
                var snap = aud.Clone();
                Bg(() =>
                {
                    AudioApply.Invalidate();
                    string err;
                    AudioCheckResult check;
                    lock (audioLock) { err = AudioApply.Apply(snap); check = AudioCheck.Run(snap); }
                    Ui(() =>
                    {
                        audioError = err;
                        audioCheck = check;
                        if (!stateText.IsDisposed) { btnA.Enabled = btnB.Enabled = btnC.Enabled = true; updateStatus(); }
                        string report = check.Report();
                        if (err != null) report = "✘ Último error: " + err + "\r\n" + report;
                        MessageBox.Show(this, report, "Diagnóstico de audio");
                    });
                });
            };
            Action<bool> link = on =>
            {
                btnA.Enabled = btnB.Enabled = btnC.Enabled = false;
                stateText.Text = on ? "Conectando… aceptá el permiso de Windows." : "Desconectando… aceptá el permiso de Windows.";
                Bg(() =>
                {
                    bool ok = EqApo.RunElevated(on ? "--audio-link" : "--audio-unlink");
                    Ui(() =>
                    {
                        AudioApply.Invalidate();
                        if (on && ok) FlushAudio();
                        if (!ok) MessageBox.Show(this, on ? "No se pudo conectar con Equalizer APO (¿se canceló el permiso?)." : "No se pudo desconectar Equalizer APO.", "G Controller");
                        if (!stateText.IsDisposed) { btnA.Enabled = btnB.Enabled = btnC.Enabled = true; updateStatus(); }
                    });
                });
            };
            // Configuración completa en un paso (PC nueva, o Windows recreó el G733): conecta Equalizer APO y lo
            // instala en la salida y el micrófono elegidos, sin reiniciar la PC.
            Action setup = () =>
            {
                btnA.Enabled = btnB.Enabled = btnC.Enabled = false;
                stateText.Text = "Configurando… aceptá el permiso de Windows (el sonido se corta unos segundos).";
                var cap = Endpoints.Find(aud.CaptureId, true);
                string args = "--audio-setup " + (aud.RenderId.Length > 0 ? aud.RenderId : "-") + " " + (cap != null ? cap.Id : "-");
                Bg(() =>
                {
                    bool ok = EqApo.RunElevated(args);
                    Ui(() =>
                    {
                        Endpoints.ForgetCache();
                        AudioApply.Invalidate();
                        audioCheck = null; // la comprobación anterior es de antes de configurar
                        FlushAudio();
                        if (!ok) MessageBox.Show(this, "No se pudo configurar (¿se canceló el permiso?). Probá con el selector de Equalizer APO y reiniciá la PC.", "G Controller");
                        if (!stateText.IsDisposed) { btnA.Enabled = btnB.Enabled = btnC.Enabled = true; updateStatus(); }
                    });
                });
            };
            updateStatus = () =>
            {
                if (stateText.IsDisposed) return;
                var render = Endpoints.Find(aud.RenderId, false);
                var mic = Endpoints.Find(aud.CaptureId, true);
                string text, a = null, b = null;
                Color col;
                actA = actB = actC = null;
                Action recheck = () => { Endpoints.ForgetCache(); AudioApply.Invalidate(); FlushAudio(); updateStatus(); };
                if (!EqApo.Installed)
                {
                    text = "Falta el motor de audio. G Controller procesa el sonido de todo Windows con Equalizer APO (gratis, código abierto). Instalalo una vez (en su selector podés no marcar nada y cerrarlo) y después tocá «Comprobar de nuevo»: G Controller configura el resto.";
                    col = Warn; a = "Descargar Equalizer APO"; actA = () => OpenShell(EqApo.DownloadUrl); b = "Comprobar de nuevo"; actB = recheck;
                }
                else if (!EqApo.Linked || (render != null && render.NeedsSetup) || (aud.MicOn && mic != null && mic.NeedsSetup))
                {
                    text = render != null && render.EfxModeMissing
                        ? "Equalizer APO está en «" + render.Label + "» pero Windows no lo carga (falta el modo de procesamiento por defecto): el sonido sale plano."
                        : render != null && render.NeedsSetup && render.HasEqApo
                        ? "Equalizer APO está en «" + render.Label + "» solo en pre-mix y G Controller trabaja en post-mix: el sonido sale plano."
                        : render != null && render.NeedsSetup
                        ? "Equalizer APO no está activo en «" + render.Label + "» (pasa en una PC nueva o si Windows recrea el dispositivo, p. ej. al desinstalar G HUB): el sonido sale plano."
                        : !EqApo.Linked
                        ? "Falta conectar G Controller con Equalizer APO."
                        : "Equalizer APO no está activo en el micrófono «" + mic.Label + "»: los filtros de micrófono no se aplican.";
                    text += " «Configurar» lo deja todo listo (salida y micrófono) sin reiniciar: Windows pide permiso una vez y el sonido se corta unos segundos.";
                    col = Warn;
                    a = "Configurar"; actA = setup;
                    b = "Comprobar de nuevo"; actB = recheck;
                }
                else if (audioError != null)
                {
                    text = audioError; col = Bad; a = "Reintentar"; actA = recheck;
                }
                else
                {
                    // Solo se dice que funciona si la prueba con el motor real lo confirma.
                    var c = audioCheck;
                    if (render == null)
                    {
                        col = Warn;
                        text = "El dispositivo elegido está desconectado: no se puede comprobar. Los ajustes se aplican solos al conectarlo.";
                    }
                    else if (c == null)
                    {
                        col = Theme.Dim;
                        text = "Comprobando con el motor de Equalizer APO…";
                    }
                    else if (c.Working)
                    {
                        col = Good;
                        if (c.Expected && c.Gains != null)
                        {
                            text = "Verificado: el motor procesa «" + render.Label + "». Medido: ";
                            for (int i = 0; i < c.Gains.Length; i++) text += (i > 0 ? " · " : "") + c.Gain(i);
                            text += ".";
                        }
                        else text = "Verificado: el motor carga la configuración de «" + render.Label + "». Sin efectos: sonido original.";
                    }
                    else
                    {
                        col = Bad;
                        text = c.Error != null ? "Error del motor de Equalizer APO: " + c.Error
                             : !c.Ran ? "No se pudo probar el motor. " + c.Detail
                             : !c.Matched ? "Equalizer APO no toma la configuración para «" + render.Label + "»: el sonido no se procesa."
                             : "La configuración carga pero los filtros no cambian el sonido (medido).";
                    }
                    if (render != null && render.FxDisabled) { text += " Las mejoras de audio de Windows están desactivadas en este dispositivo: activalas en Configuración › Sonido."; col = Warn; }
                    if (EqApo.OtherConfig) { text += " Ojo: config.txt de Equalizer APO tiene otros filtros (Peace u otro programa) que se suman a estos."; col = Warn; }
                    a = "Diagnóstico"; actA = () => runDiagnosis();
                    b = "Desconectar"; actB = () => link(false);
                }
                stateText.Text = text;
                stateText.ForeColor = col;
                btnA.Text = a ?? ""; btnA.Visible = a != null;
                btnB.Text = b ?? ""; btnB.Visible = b != null;
                // Tercer botón fijo, salvo cuando "Configurar" ya es el principal o falta instalar Equalizer APO.
                bool showC = EqApo.Installed && a != "Configurar";
                actC = showC ? setup : null;
                btnC.Visible = showC;
                stateText.Width = (showC ? btnC.Left : btnB.Left) - 16 - 16;
            };

            // ----- Columna izquierda: salida y perfiles -----
            int lx = 36, lw = 230;
            AddSmall(root, "SALIDA", lx, 148);
            var deviceBtn = new FlatButton { Size = new Size(lw, 34), Location = new Point(lx, 168) };
            Action deviceText = () =>
            {
                var r = Endpoints.Find(aud.RenderId, false);
                deviceBtn.Text = r != null ? r.Label : aud.RenderId.Length > 0 ? "Desconectado" : "Elegir salida…";
            };
            deviceBtn.Click += (s, e) =>
            {
                var menu = new ContextMenuStrip();
                foreach (var ep in Endpoints.List(false))
                {
                    var d = ep;
                    var it = new ToolStripMenuItem(d.Label + (EqApo.Installed && !d.HasEqApo ? "   (sin Equalizer APO)" : ""))
                    { Checked = string.Equals(d.Id, aud.RenderId, StringComparison.OrdinalIgnoreCase) };
                    it.Click += (o, a) => { aud.RenderId = d.Id; deviceText(); ApplyAudio(); updateStatus(); };
                    menu.Items.Add(it);
                }
                if (menu.Items.Count == 0) menu.Items.Add("No hay dispositivos de salida").Enabled = false;
                menu.Show(deviceBtn, 0, deviceBtn.Height);
            };
            refreshers.Add(deviceText);
            root.Controls.Add(deviceBtn);

            // Lista completa como en G HUB: sin cuadro con barras, la tarjeta crece y la página entera es la que se desplaza.
            var profCard = new CardPanel { Location = new Point(lx, 216), Size = new Size(lw, 380) };
            root.Controls.Add(profCard);
            profCard.Controls.Add(new Label { Text = "Perfiles", Font = Theme.Bold(12f), ForeColor = Theme.Text, AutoSize = true, Location = new Point(14, 10), BackColor = Theme.Card });
            var list = new Panel { Location = new Point(6, 42), Size = new Size(lw - 12, 10), BackColor = Theme.Card };
            profCard.Controls.Add(list);
            // Lo que va debajo de la tarjeta (aviso y volúmenes) se acomoda según el largo de la lista.
            var below = new Panel { Location = new Point(lx - 6, 600), Size = new Size(lw + 12, 150), BackColor = Theme.Back };
            root.Controls.Add(below);
            FlatButton save = null, dup = null;
            Action fillProfiles = null;
            Action refreshAll = () =>
            {
                loading = true;
                foreach (var r in refreshers) r();
                loading = false;
                title.Text = ProfileTitle();
                effects.Text = ActiveEffects();
            };
            Action<AudioProfile> choose = p =>
            {
                aud.Profile = p;
                aud.Dirty = false;
                refreshAll();
                ApplyAudio();
                BeginInvoke(fillProfiles); // después del clic: la fila que se tocó se reemplaza
            };
            fillProfiles = () =>
            {
                var gone = new Control[list.Controls.Count];
                list.Controls.CopyTo(gone, 0);
                list.Controls.Clear();
                foreach (var c in gone) c.Dispose();
                int py = 0, rw = list.Width;
                Func<string, string, PresetRow> item = (n, shown) =>
                {
                    var l = new PresetRow { Text = shown, Selected = string.Equals(n, aud.Profile.Name, StringComparison.CurrentCultureIgnoreCase), Location = new Point(0, py) };
                    l.Fit(rw);
                    list.Controls.Add(l);
                    py += l.Height + 2;
                    return l;
                };
                Action<string> header = t =>
                {
                    py += py > 0 ? 10 : 0;
                    list.Controls.Add(new Label { Text = t, Font = Theme.Bold(8f), ForeColor = Theme.Dim, AutoSize = true, Location = new Point(8, py), BackColor = Theme.Card });
                    py += 20;
                };
                const string ghub = "G HUB · ";
                header("G CONTROLLER");
                foreach (var n in AudioProfile.BuiltInNames)
                {
                    if (n.StartsWith(ghub)) continue;
                    string name = n;
                    item(name, name).Click += (s, e) => choose(AudioProfile.BuiltIn(name));
                }
                header("PREAJUSTES DE G HUB");
                foreach (var n in AudioProfile.BuiltInNames)
                {
                    if (!n.StartsWith(ghub)) continue;
                    string name = n;
                    item(name, name.Substring(ghub.Length)).Click += (s, e) => choose(AudioProfile.BuiltIn(name));
                }
                header("PERSONALIZADOS");
                var custom = AudioSettings.CustomNames();
                if (custom.Count == 0)
                {
                    list.Controls.Add(new Label { Text = "Guardá o duplicá uno.", ForeColor = Theme.Dim, AutoSize = true, Location = new Point(8, py), BackColor = Theme.Card, Font = Theme.Ui(8.5f) });
                    py += 22;
                }
                foreach (var n in custom)
                {
                    string name = n;
                    var l = item(name, name);
                    l.Click += (s, e) => choose(AudioSettings.LoadCustom(name));
                    var menu = new ContextMenuStrip();
                    menu.Items.Add("Borrar", null, (s, e) =>
                    {
                        AudioSettings.DeleteCustom(name);
                        if (string.Equals(name, aud.Profile.Name, StringComparison.CurrentCultureIgnoreCase)) aud.Dirty = true;
                        fillProfiles();
                        title.Text = ProfileTitle();
                    });
                    l.ContextMenuStrip = menu;
                }
                // Acomodar alturas: lista completa, botones al pie, y lo de abajo a continuación.
                list.Height = Math.Max(10, py);
                int by = list.Bottom + 12;
                save.Top = dup.Top = by;
                profCard.Height = by + 32 + 14;
                below.Top = profCard.Bottom + 6;
                root.Height = Math.Max(820, below.Bottom + 16);
                profCard.Invalidate();
            };
            // Pide un nombre válido (no puede pisar uno de fábrica).
            Func<string, string> askName = def =>
            {
                string name = Prompt.Ask(this, "Guardar perfil", "Nombre del perfil:", def);
                if (string.IsNullOrWhiteSpace(name)) return null;
                name = name.Trim().Replace(@"\", "-").Replace("|", "-");
                if (AudioProfile.IsBuiltIn(name)) { MessageBox.Show(this, "Ese nombre es de un perfil de fábrica. Elegí otro.", "G Controller"); return null; }
                return name;
            };
            Action<string> saveAs = name =>
            {
                if (name == null) return;
                var p = aud.Profile.Clone();
                p.Name = name;
                AudioSettings.SaveCustom(p);
                aud.Profile = p;
                aud.Dirty = false;
                aud.Save();
                title.Text = ProfileTitle();
                fillProfiles();
            };
            save = new FlatButton { Text = "GUARDAR", Filled = true, Size = new Size((lw - 28 - 8) / 2, 32), Location = new Point(14, 380 - 46) };
            dup = new FlatButton { Text = "DUPLICAR", Size = new Size((lw - 28 - 8) / 2, 32), Location = new Point(14 + (lw - 28 - 8) / 2 + 8, 380 - 46) };
            save.Click += (s, e) =>
            {
                if (AudioProfile.IsBuiltIn(aud.Profile.Name)) saveAs(askName(""));
                else saveAs(aud.Profile.Name);
            };
            dup.Click += (s, e) => saveAs(askName(aud.Profile.Name + " (copia)"));
            profCard.Controls.Add(save);
            profCard.Controls.Add(dup);
            below.Controls.Add(new Label { Text = "Clic derecho en un perfil personalizado para borrarlo.", ForeColor = Theme.Dim, AutoSize = false, Size = new Size(lw, 30), Location = new Point(6, 0), BackColor = Theme.Back, Font = Theme.Ui(8f) });

            // Acústica, como en G HUB: volumen del sistema y del micrófono (los mismos controles que Windows).
            Action noop = () => { };
            refreshers.Add(AudioRow(below, 6, 36, lw, "Volumen del sistema", 0, 100, 1, v => ((int)v).ToString(),
                () => Math.Max(0, Audio.SpeakerLevel()), v => { if (!loading) Audio.SetSpeakerLevel((int)v); }, null, null, noop, false));
            refreshers.Add(AudioRow(below, 6, 94, lw, "Micrófono", 0, 100, 1, v => ((int)v).ToString(),
                () => Math.Max(0, Audio.MicLevel()), v => { if (!loading) Audio.SetMicLevel((int)v); }, null, null, noop, false));

            // ----- Derecha -----
            int x = 290, w = W - 36 - x;
            title = new Label { Font = Theme.Bold(15f), ForeColor = Theme.Text, AutoSize = true, Location = new Point(x, 142), BackColor = Theme.Back };
            effects = new Label { Font = Theme.Ui(9f), ForeColor = Theme.Accent, AutoSize = true, Location = new Point(x + 2, 176), BackColor = Theme.Back };
            root.Controls.Add(title);
            root.Controls.Add(effects);

            // Ecualizador de 10 bandas
            var eqCard = new CardPanel { Location = new Point(x, 204), Size = new Size(w, 232) };
            root.Controls.Add(eqCard);
            var eqOn = new Check { Text = "Ecualizador de 10 bandas", Location = new Point(16, 12), Width = 260, BackColor = Theme.Card };
            eqOn.Changed += (s, e) => { aud.Profile.EqOn = eqOn.On; changed(); };
            refreshers.Add(() => eqOn.On = aud.Profile.EqOn);
            eqCard.Controls.Add(eqOn);
            var flat = new FlatButton { Text = "Plano", Size = new Size(80, 26), Location = new Point(w - 16 - 80, 8) };
            eqCard.Controls.Add(flat);
            string[] bandNames = { "31", "62", "125", "250", "500", "1K", "2K", "4K", "8K", "16K" };
            int sy = 44, sh = 132, sx = 64, step = (w - sx - 16) / 10;
            var bandSliders = new ValueSlider[10];
            for (int i = 0; i < 10; i++)
            {
                int band = i;
                int bx = sx + i * step + (step - 40) / 2;
                var sl = new ValueSlider { Vertical = true, Min = -12, Max = 12, Step = 0.5f, Location = new Point(bx, sy), Size = new Size(40, sh), BackColor = Theme.Card };
                var val = new Label { ForeColor = Theme.Dim, AutoSize = false, Size = new Size(step, 16), Location = new Point(bx + 20 - step / 2, sy + sh + 2), TextAlign = ContentAlignment.MiddleCenter, BackColor = Theme.Card, Font = Theme.Ui(8f) };
                Func<float, string> fmt = v => (v > 0 ? "+" : "") + v.ToString("0.#");
                sl.ValueChanged += (s, e) => { aud.Profile.Eq[band] = sl.Value; val.Text = fmt(sl.Value); changed(); };
                refreshers.Add(() => { sl.Value = aud.Profile.Eq[band]; val.Text = fmt(sl.Value); });
                eqCard.Controls.Add(sl);
                eqCard.Controls.Add(val);
                eqCard.Controls.Add(new Label { Text = bandNames[i], ForeColor = Theme.Text, Font = Theme.Bold(8.5f), AutoSize = false, Size = new Size(step, 16), Location = new Point(bx + 20 - step / 2, sy + sh + 20), TextAlign = ContentAlignment.MiddleCenter, BackColor = Theme.Card });
                bandSliders[i] = sl;
            }
            foreach (var mark in new[] { Tuple.Create("+12", sy + 8), Tuple.Create("0", sy + sh / 2), Tuple.Create("-12", sy + sh - 8) })
                eqCard.Controls.Add(new Label { Text = mark.Item1, ForeColor = Theme.Dim, AutoSize = false, Size = new Size(36, 14), TextAlign = ContentAlignment.MiddleRight, Location = new Point(14, mark.Item2 - 7), BackColor = Theme.Card, Font = Theme.Ui(8f) });
            eqCard.Controls.Add(new Label { Text = "dB", ForeColor = Theme.Dim, AutoSize = true, Location = new Point(28, sy + sh + 20), BackColor = Theme.Card, Font = Theme.Ui(8f) });
            flat.Click += (s, e) => { foreach (var sl in bandSliders) sl.Value = 0; };

            // Refuerzo de graves
            int half = (w - 12) / 2;
            var bassCard = new CardPanel { Location = new Point(x, 448), Size = new Size(half, 156) };
            root.Controls.Add(bassCard);
            refreshers.Add(AudioRow(bassCard, 16, 12, half - 32, "Refuerzo de graves", 0, 0, 0, null, null, null, () => aud.Profile.BassOn, v => aud.Profile.BassOn = v, changed, true));
            refreshers.Add(AudioRow(bassCard, 16, 48, half - 32, "Intensidad", 0, 12, 0.5f, v => "+" + v.ToString("0.#") + " dB", () => aud.Profile.BassDb, v => aud.Profile.BassDb = v, null, null, changed, false));
            refreshers.Add(AudioRow(bassCard, 16, 100, half - 32, "Frecuencia de corte", 40, 250, 5, v => v + " Hz", () => aud.Profile.BassHz, v => aud.Profile.BassHz = v, null, null, changed, false));

            // Envolvente virtual
            var spaceCard = new CardPanel { Location = new Point(x + half + 12, 448), Size = new Size(w - half - 12, 156) };
            root.Controls.Add(spaceCard);
            int sw = spaceCard.Width;
            refreshers.Add(AudioRow(spaceCard, 16, 12, sw - 32, "Envolvente virtual", 0, 0, 0, null, null, null, () => aud.Profile.SpaceOn, v => aud.Profile.SpaceOn = v, changed, true));
            var modes = new FlatButton[AudioProfile.SpaceModes.Length];
            int mw = (sw - 32 - 16) / 3;
            for (int i = 0; i < modes.Length; i++)
            {
                int idx = i;
                var b = new FlatButton { Text = AudioProfile.SpaceModes[i], Size = new Size(mw, 28), Location = new Point(16 + i * (mw + 8), 42) };
                b.Click += (s, e) => { aud.Profile.SpaceMode = idx; Mark(modes, idx); changed(); };
                modes[i] = b;
                spaceCard.Controls.Add(b);
            }
            refreshers.Add(() => Mark(modes, aud.Profile.SpaceMode));
            refreshers.Add(AudioRow(spaceCard, 16, 80, sw - 32, "Intensidad", 0, 100, 5, v => v + " %", () => aud.Profile.SpaceAmount, v => aud.Profile.SpaceAmount = v, null, null, changed, false));
            spaceCard.Controls.Add(new Label { Text = "Envolvente propio de G Controller (no es DTS).", ForeColor = Theme.Dim, AutoSize = true, Location = new Point(16, 134), BackColor = Theme.Card, Font = Theme.Ui(8f) });

            // Micrófono (filtros para todas las apps). No es parte del perfil: no lo marca como modificado.
            Action micWarnRefresh = null;
            Action micChanged = () =>
            {
                if (loading) return;
                ApplyAudio();
                effects.Text = ActiveEffects();
                micWarnRefresh();
            };
            var micCard = new CardPanel { Location = new Point(x, 616), Size = new Size(w, 190) };
            root.Controls.Add(micCard);
            int c3 = (w - 32 - 2 * 20) / 3;
            refreshers.Add(AudioRow(micCard, 16, 12, 320, "Filtros de micrófono (todas las apps)", 0, 0, 0, null, null, null, () => aud.MicOn, v => aud.MicOn = v, micChanged, true));
            var capBtn = new FlatButton { Size = new Size(260, 28), Location = new Point(w - 16 - 260, 8) };
            Action capText = () =>
            {
                var r = Endpoints.Find(aud.CaptureId, true);
                capBtn.Text = r != null ? r.Label : aud.CaptureId.Length > 0 ? "Micrófono desconectado" : "Elegir micrófono…";
            };
            capBtn.Click += (s, e) =>
            {
                var menu = new ContextMenuStrip();
                foreach (var ep in Endpoints.List(true))
                {
                    var d = ep;
                    var it = new ToolStripMenuItem(d.Label + (EqApo.Installed && !d.HasEqApo ? "   (sin Equalizer APO)" : ""))
                    { Checked = string.Equals(d.Id, aud.CaptureId, StringComparison.OrdinalIgnoreCase) };
                    it.Click += (o, a) => { aud.CaptureId = d.Id; capText(); ApplyAudio(); };
                    menu.Items.Add(it);
                }
                if (menu.Items.Count == 0) menu.Items.Add("No hay micrófonos").Enabled = false;
                menu.Show(capBtn, 0, capBtn.Height);
            };
            refreshers.Add(capText);
            micCard.Controls.Add(capBtn);
            int m1 = 16, m2 = 16 + c3 + 20, m3 = 16 + 2 * (c3 + 20);
            refreshers.Add(AudioRow(micCard, m1, 48, c3, "Ganancia", -10, 20, 0.5f, v => (v > 0 ? "+" : "") + v.ToString("0.#") + " dB", () => aud.MicGain, v => aud.MicGain = v, null, null, micChanged, false));
            refreshers.Add(AudioRow(micCard, m2, 48, c3, "Filtro de graves", 20, 300, 5, v => v + " Hz", () => aud.MicHpHz, v => aud.MicHpHz = v, () => aud.MicHpOn, v => aud.MicHpOn = v, micChanged, false));
            refreshers.Add(AudioRow(micCard, m3, 48, c3, "EQ de voz", 0, 0, 0, null, null, null, () => aud.MicEqOn, v => aud.MicEqOn = v, micChanged, true));
            var micPage = new FlatButton { Text = "Micrófono y voz  ›", Size = new Size(Math.Min(c3, 180), 28), Location = new Point(m3, 76) };
            micPage.Click += (s, e) => OpenMic();
            micCard.Controls.Add(micPage);
            string[] micBands = { "Graves 160 Hz", "Medios 900 Hz", "Agudos 4.5 kHz" };
            int[] mx = { m1, m2, m3 };
            for (int i = 0; i < 3; i++)
            {
                int band = i;
                refreshers.Add(AudioRow(micCard, mx[i], 112, c3, micBands[i], -15, 15, 0.5f, v => (v > 0 ? "+" : "") + v.ToString("0.#") + " dB", () => aud.MicEq[band], v => aud.MicEq[band] = v, null, null, micChanged, false));
            }
            var micWarn = new Label { ForeColor = Warn, AutoSize = false, Size = new Size(w - 32, 16), Location = new Point(16, 166), BackColor = Theme.Card, Font = Theme.Ui(8.5f) };
            micWarnRefresh = () =>
            {
                micWarn.Text = voice.Enabled && aud.MicOn
                    ? "El procesado de voz de «Micrófono y voz» también está activo: la voz pasa por los dos. Usá uno solo si suena doble."
                    : "Se aplican al micrófono en Discord, juegos y cualquier app. Puerta, compresor y limitador: en «Micrófono y voz».";
                micWarn.ForeColor = voice.Enabled && aud.MicOn ? Warn : Theme.Dim;
            };
            refreshers.Add(micWarnRefresh);
            micCard.Controls.Add(micWarn);

            audioChanged = () => { updateStatus(); if (!effects.IsDisposed) effects.Text = ActiveEffects(); };
            fillProfiles();
            refreshAll();
            updateStatus();
            audioPage.ResumeLayout();
            ShowPage(audioPage);
            CenterAudio();
        }

        // Fila: nombre (o casilla), valor a la derecha y deslizador debajo. Con onlyCheck solo pone la casilla.
        Action AudioRow(Control parent, int x, int y, int w, string name, float min, float max, float step,
            Func<float, string> fmt, Func<float> get, Action<float> set, Func<bool> getOn, Action<bool> setOn, Action changed, bool onlyCheck)
        {
            Check chk = null;
            if (getOn != null)
            {
                chk = new Check { Text = name, Location = new Point(x, y), Width = onlyCheck ? w : w - 70, BackColor = parent.BackColor };
                chk.Changed += (s, e) => { setOn(chk.On); changed(); };
                parent.Controls.Add(chk);
            }
            else AddSmall(parent, name.ToUpperInvariant(), x, y + 4);
            if (onlyCheck) return () => chk.On = getOn();
            var val = new Label { ForeColor = Theme.Text, Font = Theme.Bold(9f), AutoSize = false, Size = new Size(70, 18), Location = new Point(x + w - 70, y + 2), TextAlign = ContentAlignment.MiddleRight, BackColor = parent.BackColor };
            var sl = new ValueSlider { Min = min, Max = max, Step = step, Location = new Point(x - 6, y + 22), Size = new Size(w + 12, 24), BackColor = parent.BackColor };
            sl.ValueChanged += (s, e) => { set(sl.Value); val.Text = fmt(sl.Value); changed(); };
            parent.Controls.Add(val);
            parent.Controls.Add(sl);
            return () => { if (chk != null) chk.On = getOn(); sl.Value = get(); val.Text = fmt(sl.Value); };
        }
    }

    // Fila de preajuste como en G HUB: ancho completo, texto que baja de renglón si es largo,
    // resaltado al pasar el mouse y barra de color en el elegido.
    class PresetRow : Control
    {
        public bool Selected;
        bool hot;
        const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;

        public PresetRow()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
            Cursor = Cursors.Hand;
        }

        static readonly Font Normal = Theme.Ui(9.5f), Strong = Theme.Bold(9.5f);
        Font RowFont { get { return Selected ? Strong : Normal; } }

        // Ancho fijo y alto según el texto (uno o más renglones).
        public void Fit(int width)
        {
            var sz = TextRenderer.MeasureText(Text, RowFont, new Size(width - 26, 0), Flags);
            Size = new Size(width, Math.Max(30, sz.Height + 12));
        }

        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Selected || hot)
                using (var p = Art.Round(new RectangleF(0, 0, Width - 1, Height - 1), 6))
                using (var b = new SolidBrush(Selected ? Color.FromArgb(34, 52, 70) : Theme.CardHot)) g.FillPath(b, p);
            if (Selected)
                using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, 5, 3, Height - 10);
            TextRenderer.DrawText(g, Text, RowFont, new Rectangle(14, 0, Width - 26, Height), Selected ? Theme.Accent : Theme.Text, Flags);
        }
    }

    // Tarjeta redondeada (los controles de adentro usan el color de la tarjeta).
    class CardPanel : Panel
    {
        public CardPanel() { DoubleBuffered = true; BackColor = Theme.Card; }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Art.Round(new RectangleF(0, 0, Width - 1, Height - 1), 8))
            using (var b = new SolidBrush(Theme.Card)) g.FillPath(b, p);
        }
    }
}
