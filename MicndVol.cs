using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--apply-update")
        {
            UpdateService.Apply(args);
            return;
        }
        if (args.Length == 2 && args[0] == "--check")
        {
            using (var audio = new Audio())
            using (var report = new StreamWriter(args[1], false, Encoding.UTF8))
            {
                foreach (Flow flow in new[] { Flow.Capture, Flow.Render })
                {
                    report.WriteLine(flow);
                    foreach (Device device in audio.Devices(flow))
                        report.WriteLine(device.Name);
                    string id = audio.DefaultId(flow);
                    if (id != null)
                        report.WriteLine("Volume: " + audio.Volume(id, null));
                }
            }
            return;
        }

        if(args.Length==1 && args[0]=="--install-voice") {
            try { Cable.Install(); }
            catch(Exception ex) { MessageBox.Show(ex.Message,"MicndVol"); }
        }
        bool first;
        using (var instance = new Mutex(true, @"Local\MicVol.Tray", out first))
        {
            if (!first) return;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                using (var window = new TrayWindow())
                    Application.Run();
            }
            catch (Exception error)
            {
                MessageBox.Show(error.Message, "MicndVol", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}

internal sealed partial class TrayWindow : Form
{
    private readonly Audio audio = new Audio();
    private readonly NotifyIcon tray;
    private readonly ContextMenuStrip menu = new ContextMenuStrip();
    private readonly UpdateService updates;
    private readonly System.Windows.Forms.Timer updateDelay = new System.Windows.Forms.Timer();
    private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    private readonly ComboBox microphones = new ComboBox();
    private readonly ComboBox speakers = new ComboBox();
    private readonly VolumeSlider volume = new VolumeSlider();
    private readonly VolumeSlider outputVolume = new VolumeSlider();
    private readonly Label percent = new Label();
    private readonly Label outputPercent = new Label();
    private readonly Label status = new Label();
    private readonly CheckBox hold = new CheckBox();
    private readonly Button close = new PopupCloseButton();
    private readonly FixationTip help = new FixationTip();
    private readonly System.Windows.Forms.Timer helpDelay = new System.Windows.Forms.Timer();
    private Point helpAnchor;
    private readonly System.Windows.Forms.Timer animation = new System.Windows.Forms.Timer();
    private readonly System.Windows.Forms.Timer dismiss = new System.Windows.Forms.Timer();
    private readonly System.Windows.Forms.Timer volumeWrites = new System.Windows.Forms.Timer();
    private Icon icon;
    private bool lightTaskbar;
    private Point restingLocation;
    private double progress;
    private bool opening;
    private bool refreshOnOpen;
    private bool dark;
    private Color surface;
    private bool updating;
    private bool restoringLock;
    private int target;
    private string microphoneId;
    private string speakerId;
    private string pendingMicId;
    private string pendingSpeakerId;
    private int pendingMicLevel;
    private int pendingSpeakerLevel;

    // Explorer creates a per-executable entry asynchronously on Windows 11.
    private int visibilityAttempts = 10;

    private void ShowTrayIconOnce()
    {
        if (visibilityAttempts <= 0) return;
        visibilityAttempts--;
        try
        {
            using (var settings = Registry.CurrentUser.CreateSubKey(@"Software\MicVol"))
            using (var icons = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
            {
                string path = Application.ExecutablePath;
                if (icons == null || string.Equals(settings.GetValue("TrayPath") as string, path,
                                                   StringComparison.OrdinalIgnoreCase))
                {
                    visibilityAttempts = 0;
                    return;
                }
                foreach (string name in icons.GetSubKeyNames())
                {
                    using (var entry = icons.OpenSubKey(name))
                    {
                        if (entry == null || !string.Equals(entry.GetValue("ExecutablePath") as string,
                                                            path, StringComparison.OrdinalIgnoreCase)) continue;
                        bool initialize = entry.GetValue("IsPromoted") == null;
                        if (initialize)
                        {
                            using (var writable = icons.OpenSubKey(name, true))
                            {
                                if (writable == null) return;
                                writable.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                            }
                        }
                        settings.SetValue("TrayPath", path);
                        visibilityAttempts = 0;
                        if (initialize)
                        {
                            tray.Visible = false;
                            tray.Visible = true;
                        }
                        return;
                    }
                }
            }
        }
        catch (UnauthorizedAccessException) { visibilityAttempts = 0; }
        catch (System.Security.SecurityException) { visibilityAttempts = 0; }
        catch (IOException) { }
    }

    public TrayWindow()
    {
        Text = "MicndVol";
        ClientSize = new Size(380, 397);
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        BackColor = Color.White;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        KeyPreview = true;

        var title = new Label { Text = "MicndVol", Font = new Font(Font, FontStyle.Bold) };
        title.SetBounds(20, 15, 100, 26);
        Controls.Add(title);
        close.Text = "✕";
        close.AccessibleName = Ui.Text("Закрыть окно", "Close panel");
        close.FlatStyle = FlatStyle.Flat;
        close.FlatAppearance.BorderSize = 0;
        close.FlatAppearance.MouseOverBackColor = Color.FromArgb(196, 43, 28);
        close.FlatAppearance.MouseDownBackColor = Color.FromArgb(160, 35, 25);
        close.SetBounds(320, 7, 46, 34);
        close.MouseEnter += delegate { close.ForeColor = Color.White; };
        close.MouseLeave += delegate { close.ForeColor = ThemeText; };
        close.Click += delegate { ClosePopup(); };
        Controls.Add(close);
        AddLabel(Ui.Text("Микрофон", "Microphone"), 27, 63, 300);
        ConfigureCombo(microphones, 89, Flow.Capture);
        AddLabel(Ui.Text("Громкость", "Volume"), 27, 129, 210);
        percent.SetBounds(278, 129, 71, 23);
        percent.TextAlign = ContentAlignment.TopRight;
        Controls.Add(percent);
        volume.SetBounds(27, 150, 326, 33);
        volume.AccessibleName = Ui.Text("Громкость микрофона", "Microphone volume");
        volume.Scroll += delegate
        {
            if (microphoneId == null) return;
            pendingMicId = microphoneId;
            pendingMicLevel = volume.Value;
            target = pendingMicLevel;
            percent.Text = target + "%";
            if (volume.Capture) volumeWrites.Start();
            else FlushVolume();
        };
        volume.MouseCaptureChanged += delegate { if (!volume.Capture) FlushVolume(); };
        Controls.Add(volume);

        hold.Text = Ui.Text("Зафиксировать громкость микрофона", "Lock microphone volume");
        hold.SetBounds(27, 186, 326, 28);
        Controls.Add(hold);
        hold.AccessibleDescription = FixationTip.Description;
        helpDelay.Tick += delegate { ShowFixationTip(); };
        hold.MouseEnter += delegate { QueueFixationTip(); };
        hold.MouseMove += delegate { QueueFixationTip(); };
        hold.MouseLeave += delegate { HideFixationTip(); };
        AddLabel(Ui.Text("Вывод звука", "Audio output"), 27, 240, 310);
        ConfigureCombo(speakers, 266, Flow.Render);
        AddLabel(Ui.Text("Громкость", "Volume"), 27, 306, 210);
        outputPercent.SetBounds(278, 306, 71, 23);
        outputPercent.TextAlign = ContentAlignment.TopRight;
        Controls.Add(outputPercent);
        outputVolume.SetBounds(27, 327, 326, 33);
        outputVolume.AccessibleName = Ui.Text("Громкость вывода звука", "Output volume");
        outputVolume.Scroll += delegate
        {
            if (speakerId == null) return;
            pendingSpeakerId = speakerId;
            pendingSpeakerLevel = outputVolume.Value;
            outputPercent.Text = pendingSpeakerLevel + "%";
            if (outputVolume.Capture) volumeWrites.Start();
            else FlushVolume();
        };
        outputVolume.MouseCaptureChanged += delegate { if (!outputVolume.Capture) FlushVolume(); };
        Controls.Add(outputVolume);
        status.SetBounds(20, 371, 340, 23);
        status.ForeColor = Color.Firebrick;
        status.AutoEllipsis = true;
        status.AccessibleName = Ui.Text("Состояние", "Status");
        Controls.Add(status);
        ConfigureVoice();
        Resize += delegate { SetPopupShape(); };
        SetPopupShape();
        ApplyTheme();
        volumeWrites.Interval = 50;
        volumeWrites.Tick += delegate { FlushVolume(); };

        hold.CheckedChanged += delegate
        {
            if (restoringLock || microphoneId == null) return;
            Run(delegate
            {
                string current = PhysicalSource();
                if (current != microphoneId)
                {
                    UpdateVolume();
                    return;
                }
                try
                {
                    if (hold.Checked) target = audio.Volume(current, null);
                    using (RegistryKey key = Registry.CurrentUser.CreateSubKey(DeviceSettingsPath(Flow.Capture, current)))
                    {
                        if (hold.Checked) key.SetValue("Volume", target);
                        key.SetValue("Locked", hold.Checked ? 1 : 0);
                    }
                }
                catch (COMException)
                {
                    hold.Checked = false;
                    throw;
                }
            });
        };

        lightTaskbar = ReadLightTaskbar();
        icon = CreateIcon(lightTaskbar);
        Icon = icon;
        menu.Items.Add(Ui.Text("Открыть MicndVol", "Open MicndVol"), null, delegate { Open(Cursor.Position); });
        var updateItem = new ToolStripMenuItem(Ui.Text("Проверить обновления", "Check for updates"));
        updates = new UpdateService(updateItem);
        updateItem.Click += delegate { updates.Check(true); };
        menu.Items.Add(updateItem);
        menu.Items.Add(Ui.Text("Выход", "Exit"), null, delegate { Application.ExitThread(); });
        tray = new NotifyIcon { Text = Ui.Text("MicndVol — микрофон и звук", "MicndVol — microphone and sound"), Icon = icon, ContextMenuStrip = menu, Visible = true };
        tray.MouseClick += delegate(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            dismiss.Stop();
            if (Visible && opening) ClosePopup();
            else Open(Cursor.Position);
        };
        animation.Interval = 15;
        animation.Tick += delegate { AdvanceAnimation(); };
        dismiss.Interval = 180;
        dismiss.Tick += delegate
        {
            dismiss.Stop();
            ClosePopup();
        };
        Deactivate += delegate
        {
            HideFixationTip();
            if (opening) dismiss.Start();
        };
        KeyDown += delegate(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape && !microphones.DroppedDown && !sourceCombo.DroppedDown && !speakers.DroppedDown)
            {
                ClosePopup();
                e.Handled = true;
            }
        };
        FormClosing += delegate(object sender, FormClosingEventArgs e)
        {
            if (e.CloseReason != CloseReason.UserClosing) return;
            e.Cancel = true;
            ClosePopup();
        };
        timer.Interval = 500;
        timer.Tick += delegate
        {
            if (animation.Enabled) return;
            ShowTrayIconOnce();
            RefreshTrayIcon();
            if (!volume.Capture) Run(delegate { UpdateVolume(); });
            if (!outputVolume.Capture) Run(delegate { UpdateOutputVolume(); });
            RefreshVoice();
            if (Visible && opening && dark != ReadDarkTheme()) ApplyTheme();
        };
        ShowTrayIconOnce();
        timer.Start();
        updateDelay.Interval = 20000;
        updateDelay.Tick += delegate
        {
            updateDelay.Stop();
            updates.Check(false);
        };
        updateDelay.Start();
    }

    private void QueueFixationTip()
    {
        if (!opening || !hold.Enabled) return;
        helpDelay.Stop();
        if (help.Visible && Math.Abs(Cursor.Position.X - helpAnchor.X) < hold.Font.Height * 3) return;
        helpDelay.Interval = help.Visible ? 300 : 500;
        helpDelay.Start();
    }

    private void ShowFixationTip()
    {
        helpDelay.Stop();
        Point cursor = Cursor.Position;
        Rectangle row = hold.RectangleToScreen(hold.ClientRectangle);
        if (!Visible || !opening || !hold.Enabled || !row.Contains(cursor)) return;
        helpAnchor = cursor;
        help.Present(this, row, cursor, hold.Font, surface, ThemeText,
            dark ? Color.FromArgb(86, 90, 99) : Color.FromArgb(185, 199, 218));
    }

    private void HideFixationTip()
    {
        helpDelay.Stop();
        if (help.Visible) help.Hide();
    }

    private void FlushVolume()
    {
        volumeWrites.Stop();
        if (pendingMicId != null)
        {
            string id = pendingMicId;
            pendingMicId = null;
            Run(delegate
            {
                if (id == PhysicalSource())
                {
                    audio.SetVolume(id, pendingMicLevel);
                    SaveVolume(Flow.Capture, id, pendingMicLevel);
                }
            });
        }
        if (pendingSpeakerId != null)
        {
            string id = pendingSpeakerId;
            pendingSpeakerId = null;
            Run(delegate
            {
                if (id != audio.DefaultId(Flow.Render)) return;
                audio.SetVolume(id, pendingSpeakerLevel);
                SaveVolume(Flow.Render, id, pendingSpeakerLevel);
            });
        }
    }

    private void AddLabel(string text, int x, int y, int width)
    {
        var label = new Label { Text = text };
        label.SetBounds(x, y, width, 24);
        Controls.Add(label);
    }

    private void ConfigureCombo(ComboBox combo, int y, Flow flow)
    {
        combo.SetBounds(27, y, 326, 30);
        combo.DropDownStyle = ComboBoxStyle.DropDownList;
        combo.FlatStyle = FlatStyle.Flat;
        combo.DrawMode = DrawMode.OwnerDrawFixed;
        combo.ItemHeight = Font.Height + 7;
        combo.IntegralHeight = false;
        combo.DrawItem += delegate(object sender, DrawItemEventArgs e)
        {
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var fill = new SolidBrush(selected
                ? (dark ? Color.FromArgb(65, 75, 86) : Color.FromArgb(221, 236, 250))
                : combo.BackColor))
                e.Graphics.FillRectangle(fill, e.Bounds);
            if (e.Index < 0) return;
            Rectangle textBounds = Rectangle.Inflate(e.Bounds, -8, 0);
            TextRenderer.DrawText(e.Graphics, combo.Items[e.Index].ToString(), combo.Font, textBounds,
                ThemeText, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        };
        combo.AccessibleName = flow == Flow.Capture ? Ui.Text("Микрофон", "Microphone") : Ui.Text("Динамики / наушники", "Speakers / headphones");
        combo.DropDown += delegate
        {
            Run(delegate { RefreshDevices(combo, flow); });
            SizeDeviceList(combo);
        };
        combo.SelectionChangeCommitted += delegate
        {
            if (updating || !(combo.SelectedItem is Device)) return;
            Run(delegate
            {
                try
                {
                    string selected = ((Device)combo.SelectedItem).Id;
                    if (flow == Flow.Capture) ChooseSource(selected);
                    else audio.SetDefault(selected);
                }
                finally { SelectDevice(combo, flow == Flow.Capture ? PhysicalSource() : audio.DefaultId(flow)); }
                if (flow == Flow.Capture) UpdateVolume();
                else UpdateOutputVolume();
            });
        };
        Controls.Add(combo);
    }

    private void Open(Point anchor)
    {
        dismiss.Stop();
        if (Visible)
        {
            opening = true;
            if (!ContainsFocus) Activate();
            Animate();
            return;
        }
        if (dark != ReadDarkTheme()) ApplyTheme();
        Rectangle bounds = Screen.FromPoint(anchor).WorkingArea;
        restingLocation = Fit(bounds, anchor);
        opening = true;
        refreshOnOpen = true;
        progress = SystemInformation.IsMenuAnimationEnabled ? 0 : 1;
        PaintAnimation();
        Show();
        restingLocation = Fit(bounds, anchor);
        PaintAnimation();
        Activate();
        Animate();
    }

    private void ClosePopup()
    {
        dismiss.Stop();
        if (!Visible) return;
        HideFixationTip();
        opening = false;
        Animate();
        if (pendingMicId != null || pendingSpeakerId != null)
            BeginInvoke((MethodInvoker)delegate { FlushVolume(); });
    }

    private void Animate()
    {
        if (SystemInformation.IsMenuAnimationEnabled) animation.Start();
        else
        {
            progress = opening ? 1 : 0;
            PaintAnimation();
            FinishAnimation();
        }
    }

    private void AdvanceAnimation()
    {
        progress = opening ? Math.Min(1, progress + 0.125) : Math.Max(0, progress - 0.2);
        PaintAnimation();
        if (progress != 0 && progress != 1) return;
        animation.Stop();
        FinishAnimation();
    }

    private void FinishAnimation()
    {
        if (!opening)
        {
            Hide();
            return;
        }
        if (!refreshOnOpen) return;
        BeginInvoke((MethodInvoker)delegate
        {
            if (!Visible || !opening || !refreshOnOpen || animation.Enabled) return;
            refreshOnOpen = false;
            Run(delegate
            {
                if (!microphones.DroppedDown) RefreshDevices(microphones, Flow.Capture);
                if (!sourceCombo.DroppedDown) RefreshDevices(sourceCombo, Flow.Capture);
                if (!speakers.DroppedDown) RefreshDevices(speakers, Flow.Render);
                if (!volume.Capture) UpdateVolume();
                if (!outputVolume.Capture) UpdateOutputVolume();
                RefreshVoice();
                SizeDeviceList(microphones);
                SizeDeviceList(speakers);
            });
        });
    }

    private void PaintAnimation()
    {
        double remaining = 1 - progress;
        Location = new Point(restingLocation.X, restingLocation.Y + (int)(16 * remaining * remaining));
    }

    private Color ThemeText { get { return dark ? Color.WhiteSmoke : Color.FromArgb(26, 26, 26); } }

    private static bool ReadDarkTheme()
    {
        return Equals(Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1), 0);
    }

    private void ApplyTheme()
    {
        dark = ReadDarkTheme();
        BackColor = dark ? Color.FromArgb(32, 33, 36) : Color.FromArgb(239, 243, 249);
        surface = dark ? Color.FromArgb(44, 46, 51) : Color.FromArgb(251, 252, 254);
        ForeColor = ThemeText;
        foreach (Control control in Controls)
        {
            control.ForeColor = ThemeText;
            control.BackColor = control.Top > close.Bottom && control != status
                ? surface : BackColor;
        }
        sourceCombo.BackColor = microphones.BackColor = speakers.BackColor = dark ? Color.FromArgb(59, 61, 67) : Color.FromArgb(232, 238, 246);
        foreach (VolumeSlider slider in new[] { volume, outputVolume, processedVolume })
        {
            slider.Accent = dark ? Color.FromArgb(127, 192, 255) : Color.FromArgb(0, 100, 191);
            slider.Rail = dark ? Color.FromArgb(113, 118, 129) : Color.FromArgb(161, 174, 193);
            slider.Invalidate();
        }
        levelsTab.BackColor = processingPage ? BackColor : surface;
        voiceTab.BackColor = processingPage ? surface : BackColor;
        (processingPage ? voiceTab : levelsTab).ForeColor = volume.Accent;
        status.ForeColor = dark ? Color.LightSalmon : Color.Firebrick;
        if (help.Visible) ShowFixationTip();
        Invalidate();
    }

    private void SetPopupShape()
    {
        int width = ClientSize.Width;
        int height = ClientSize.Height;
        int diameter = Math.Max(12, width * 20 / 380);
        using (var shape = new GraphicsPath())
        {
            shape.AddArc(0, 0, diameter, diameter, 180, 90);
            shape.AddArc(width - diameter, 0, diameter, diameter, 270, 90);
            shape.AddArc(width - diameter, height - diameter, diameter, diameter, 0, 90);
            shape.AddArc(0, height - diameter, diameter, diameter, 90, 90);
            shape.CloseFigure();
            Region previous = Region;
            Region = new Region(shape);
            if (previous != null) previous.Dispose();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var border = new Pen(dark ? Color.FromArgb(74, 77, 83) : Color.FromArgb(205, 215, 229)))
        using (var fill = new SolidBrush(surface))
        {
            int margin = microphones.Left / 2;
            int sectionInset = microphones.Height + 7;
            int gap = Math.Max(5, Font.Height / 2);
            foreach (Rectangle card in new[] {
                Rectangle.FromLTRB(margin, microphones.Top - sectionInset, Width - margin, hold.Bottom + gap),
                Rectangle.FromLTRB(margin, speakers.Top - sectionInset, Width - margin, outputVolume.Bottom + gap)
            })
            {
                using (var shape = new GraphicsPath())
                {
                    int arc = 2 * gap;
                    shape.AddArc(card.Left, card.Top, arc, arc, 180, 90);
                    shape.AddArc(card.Right - arc, card.Top, arc, arc, 270, 90);
                    shape.AddArc(card.Right - arc, card.Bottom - arc, arc, arc, 0, 90);
                    shape.AddArc(card.Left, card.Bottom - arc, arc, arc, 90, 90);
                    shape.CloseFigure();
                    e.Graphics.FillPath(fill, shape);
                    e.Graphics.DrawPath(border, shape);
                }
            }
        }
    }

    private Point Fit(Rectangle bounds, Point anchor)
    {
        int gap = Math.Max(6, Font.Height / 2);
        int x = anchor.X - Width / 2;
        int y = anchor.Y - Height - gap;
        if (anchor.Y < bounds.Top) y = bounds.Top + gap;
        if (anchor.X < bounds.Left || anchor.X >= bounds.Right)
        {
            x = anchor.X < bounds.Left ? bounds.Left + gap : bounds.Right - Width - gap;
            y = anchor.Y - Height / 2;
        }
        return new Point(
            Math.Max(bounds.Left, Math.Min(bounds.Right - Width, x)),
            Math.Max(bounds.Top, Math.Min(bounds.Bottom - Height, y)));
    }

    private void RefreshDevices(ComboBox combo, Flow flow)
    {
        List<Device> devices = audio.Devices(flow);
        devices.RemoveAll(Cable.IsCable);
        string current = flow == Flow.Capture ? PhysicalSource() : audio.DefaultId(flow);
        combo.BeginUpdate();
        try
        {
            combo.Items.Clear();
            foreach (Device device in devices) combo.Items.Add(device);
            if (devices.Count == 0) combo.Items.Add(Ui.Text("Устройства не найдены", "No devices found"));
            SelectDevice(combo, current);
        }
        finally { combo.EndUpdate(); }
    }

    private static void SizeDeviceList(ComboBox combo)
    {
        Rectangle control = combo.RectangleToScreen(combo.ClientRectangle);
        Rectangle screen = Screen.FromRectangle(control).WorkingArea;
        int available = Math.Max(control.Top - screen.Top, screen.Bottom - control.Bottom);
        int visibleRows = Math.Max(1, Math.Min(8, (available - 4) / combo.ItemHeight));
        combo.DropDownHeight = Math.Max(1, Math.Min(combo.Items.Count, visibleRows)) * combo.ItemHeight + 4;
        combo.DropDownWidth = combo.Width;
    }

    private void UpdateOutputVolume()
    {
        string id = audio.DefaultId(Flow.Render);
        if (id != null && id != speakerId &&
            audio.Devices(Flow.Render).Exists(d => d.Id == id && Cable.IsCable(d))) id = null;
        bool changed = id != speakerId;
        if (!changed && !Visible) return;
        if (!speakers.DroppedDown) SelectDevice(speakers, id);
        outputVolume.Enabled = id != null;
        if (id == null)
        {
            speakerId = null;
            outputPercent.Text = "—";
            return;
        }
        int level = audio.Volume(id, changed ? ReadVolume(Flow.Render, id) : null);
        speakerId = id;
        if (!outputVolume.Capture) outputVolume.Value = level;
        outputPercent.Text = level + "%";
    }

    private void SelectDevice(ComboBox combo, string id)
    {
        updating = true;
        try
        {
            int index = -1;
            for (int i = 0; i < combo.Items.Count; i++)
            {
                var device = combo.Items[i] as Device;
                if (device != null && device.Id == id) { index = i; break; }
            }
            if (index < 0 && combo.Items.Count == 1 && combo.Items[0] is string) index = 0;
            if (combo.SelectedIndex != index) combo.SelectedIndex = index;
        }
        finally { updating = false; }
    }

    private string savedSource = Registry.GetValue(Settings, "PhysicalSource", null) as string;

    private void RememberSource(string id)
    {
        if (savedSource == id) return;
        Registry.SetValue(Settings, "PhysicalSource", id);
        savedSource = id;
    }

    private string PhysicalSource()
    {
        string current = audio.DefaultId(Flow.Capture);
        if (current == null || current == microphoneId) return current;
        var devices = audio.Devices(Flow.Capture);
        Device endpoint = devices.Find(d => d.Id == current);
        if (endpoint == null) return null;
        if (!Cable.IsCable(endpoint))
        {
            RememberSource(current);
            return current;
        }
        // Never start recording an arbitrary microphone when the saved source is missing.
        return devices.Exists(d => d.Id == savedSource && !Cable.IsCable(d)) ? savedSource : null;
    }

    private void ChooseSource(string id)
    {
        string current = audio.DefaultId(Flow.Capture);
        if (!audio.Devices(Flow.Capture).Exists(d => d.Id == current && Cable.IsCable(d)))
            audio.SetDefault(id);
        RememberSource(id);
    }

    private void UpdateVolume()
    {
        string id = PhysicalSource();
        if (Visible && !sourceCombo.DroppedDown) SelectDevice(sourceCombo, id);
        bool changed = id != microphoneId;
        if (!changed && !Visible && !hold.Checked) return;
        if (Visible && !microphones.DroppedDown) SelectDevice(microphones, id);
        volume.Enabled = hold.Enabled = id != null;
        if (id == null)
        {
            microphoneId = null;
            RestoreLock(false);
            percent.Text = "—";
            return;
        }

        int level = audio.Volume(id, changed ? ReadVolume(Flow.Capture, id) : null);
        if (changed)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(DeviceSettingsPath(Flow.Capture, id)))
                RestoreLock(key != null && Equals(key.GetValue("Locked"), 1));
            target = level;
            microphoneId = id;
        }
        if (hold.Checked && level != target)
            level = audio.Volume(id, target);
        if (!volume.Capture) volume.Value = level;
        percent.Text = level + "%";
    }

    private void RestoreLock(bool locked)
    {
        restoringLock = true;
        try { hold.Checked = locked; }
        finally { restoringLock = false; }
    }

    private static string DeviceSettingsPath(Flow flow, string id)
    {
        return @"Software\MicVol\Devices\" + flow + @"\" + id;
    }

    private static int? ReadVolume(Flow flow, string id)
    {
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(DeviceSettingsPath(flow, id)))
        {
            var level = key == null ? null : key.GetValue("Volume") as int?;
            return level >= 0 && level <= 100 ? level : null;
        }
    }

    private static void SaveVolume(Flow flow, string id, int level)
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(DeviceSettingsPath(flow, id)))
            key.SetValue("Volume", level);
    }


    private void Run(Action operation)
    {
        try
        {
            operation();
            status.Text = "";
        }
        catch (COMException error)
        {
            status.Text = Ui.Text("Ошибка звука (0x", "Audio error (0x") + error.ErrorCode.ToString("X8") + ")";
        }
        catch (UnauthorizedAccessException)
        {
            status.Text = Ui.Text("Нет доступа к настройкам громкости.", "Cannot access saved volume settings.");
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            StopVoice(); timer.Dispose();
            updateDelay.Dispose();
            updates.Dispose();
            volumeWrites.Dispose();
            helpDelay.Dispose();
            help.Dispose();
            animation.Dispose();
            dismiss.Dispose();
            if (tray != null) { tray.Visible = false; tray.Dispose(); }
            menu.Dispose();
            audio.Dispose();
        }
        base.Dispose(disposing);
        if (disposing && icon != null) icon.Dispose();
    }

    private static bool ReadLightTaskbar()
    {
        return Equals(Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "SystemUsesLightTheme", 0), 1);
    }

    private void RefreshTrayIcon()
    {
        bool light = ReadLightTaskbar();
        if (light == lightTaskbar) return;
        Icon next = CreateIcon(light);
        Icon previous = icon;
        tray.Icon = next;
        Icon = next;
        icon = next;
        lightTaskbar = light;
        previous.Dispose();
    }

    private static Icon CreateIcon(bool lightTaskbar)
    {
        Color glyph = lightTaskbar ? Color.FromArgb(27, 27, 27) : Color.White;
        using (var bitmap = new Bitmap(32, 32))
        using (Graphics graphics = Graphics.FromImage(bitmap))
        using (var line = new Pen(glyph, 2.5f))
        using (var fill = new SolidBrush(glyph))
        using (var capsule = new GraphicsPath())
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            line.StartCap = line.EndCap = LineCap.Round;
            capsule.AddArc(11, 3, 10, 10, 180, 180);
            capsule.AddArc(11, 10, 10, 10, 0, 180);
            capsule.CloseFigure();
            graphics.FillPath(fill, capsule);
            graphics.DrawArc(line, 7, 7, 18, 18, 0, 180);
            graphics.DrawLine(line, 16, 25, 16, 29);
            graphics.DrawLine(line, 12, 29, 20, 29);
            IntPtr handle = bitmap.GetHicon();
            try { return (Icon)Icon.FromHandle(handle).Clone(); }
            finally { DestroyIcon(handle); }
        }
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
}

internal sealed class FixationTip : Form
{
    public static readonly string Description = Ui.Text("Возвращает выбранную громкость,\nесли её меняет другое приложение.\nСохраняется для этого микрофона.", "Restores the selected microphone level\nif another app changes it.\nSaved for this microphone.");
    private const TextFormatFlags TextFlags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    private Color outline;
    private int padding;

    public FixationTip()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None;
        AccessibleRole = AccessibleRole.ToolTip;
        DoubleBuffered = true;
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle |= 0x08000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
            return parameters;
        }
    }

    public void Present(Form owner, Rectangle row, Point cursor, Font font, Color background, Color text, Color border)
    {
        Font = font;
        BackColor = background;
        ForeColor = text;
        outline = border;
        padding = Math.Max(9, font.Height * 2 / 3);
        Size measured = TextRenderer.MeasureText(Description, font, Size.Empty, TextFlags);
        Size size = new Size(measured.Width + 2 * padding, measured.Height + 2 * padding);
        Rectangle screen = Screen.FromPoint(cursor).WorkingArea;
        int x = Math.Max(screen.Left, Math.Min(screen.Right - size.Width, cursor.X - size.Width / 3));
        int y = row.Bottom + 5;
        if (y + size.Height > screen.Bottom) y = row.Top - size.Height - 5;
        Bounds = new Rectangle(x, Math.Max(screen.Top, y), size.Width, size.Height);

        using (GraphicsPath path = Outline(ClientRectangle))
        {
            Region previous = Region;
            Region = new Region(path);
            if (previous != null) previous.Dispose();
        }
        Invalidate();
        if (!Visible) Show(owner);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(outline))
        using (GraphicsPath path = Outline(Rectangle.Inflate(ClientRectangle, -1, -1)))
            e.Graphics.DrawPath(pen, path);
        TextRenderer.DrawText(e.Graphics, Description, Font,
            Rectangle.Inflate(ClientRectangle, -padding, -padding), ForeColor, TextFlags);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0084) // WM_NCHITTEST
        {
            message.Result = new IntPtr(-1); // HTTRANSPARENT
            return;
        }
        base.WndProc(ref message);
    }

    private GraphicsPath Outline(Rectangle bounds)
    {
        int diameter = Math.Max(12, Font.Height);
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class PopupCloseButton : Button
{
    public PopupCloseButton()
    {
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
    }

    protected override bool ShowFocusCues { get { return false; } }
}

internal sealed class VolumeSlider : Control
{
    private int level;
    public Color Accent { get; set; }
    public Color Rail { get; set; }
    public event EventHandler Scroll;

    public VolumeSlider()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleRole = AccessibleRole.Slider;
    }

    public int Value
    {
        get { return level; }
        set
        {
            int next = Math.Max(0, Math.Min(100, value));
            if (next == level) return;
            level = next;
            AccessibleDescription = level + "%";
            Invalidate();
        }
    }

    private int Inset { get { return Math.Max(9, Height / 3); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        int center = Height / 2;
        int thumb = Inset + (Width - 2 * Inset) * level / 100;
        int radius = Math.Max(7, Height / 4);
        Color active = Enabled ? Accent : Rail;
        using (var track = new Pen(Rail, Math.Max(3, Height / 8)))
        using (var filled = new Pen(active, Math.Max(3, Height / 8)))
        using (var dot = new SolidBrush(active))
        using (var rim = new SolidBrush(BackColor))
        {
            track.StartCap = track.EndCap = filled.StartCap = filled.EndCap = LineCap.Round;
            e.Graphics.DrawLine(track, Inset, center, Width - Inset, center);
            if (thumb > Inset) e.Graphics.DrawLine(filled, Inset, center, thumb, center);
            e.Graphics.FillEllipse(rim, thumb - radius - 2, center - radius - 2, 2 * radius + 4, 2 * radius + 4);
            e.Graphics.FillEllipse(dot, thumb - radius, center - radius, 2 * radius, 2 * radius);
        }
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        Capture = true;
        SetFromPointer(e.X, true);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Capture) SetFromPointer(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) Capture = false;
        base.OnMouseUp(e);
    }

    private void SetFromPointer(int x, bool commit = false)
    {
        ChangeLevel((int)Math.Round(100.0 * (x - Inset) / Math.Max(1, Width - 2 * Inset)), commit);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
            case Keys.PageUp: case Keys.PageDown: case Keys.Home: case Keys.End:
                return true;
            default: return base.IsInputKey(keyData);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.KeyCode)
        {
            case Keys.Left: case Keys.Down: ChangeLevel(level - 1); break;
            case Keys.Right: case Keys.Up: ChangeLevel(level + 1); break;
            case Keys.PageDown: ChangeLevel(level - 5); break;
            case Keys.PageUp: ChangeLevel(level + 5); break;
            case Keys.Home: ChangeLevel(0); break;
            case Keys.End: ChangeLevel(100, true); break;
            default: base.OnKeyDown(e); return;
        }
        e.Handled = true;
    }

    private void ChangeLevel(int value, bool commit = false)
    {
        int previous = level;
        Value = value;
        if ((commit || level != previous) && Scroll != null) Scroll(this, EventArgs.Empty);
    }
}

internal static class Ui
{
    private static readonly bool Russian = System.Globalization.CultureInfo.CurrentUICulture
        .TwoLetterISOLanguageName == "ru";

    public static string Text(string russian, string english)
    {
        return Russian ? russian : english;
    }
}
