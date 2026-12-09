using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

class TufAmbient : Form
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int length,
        byte[] output, int capacity, out int returned, IntPtr overlapped);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    [DllImport("gdi32.dll")] static extern bool StretchBlt(IntPtr dst, int x, int y, int w, int h,
        IntPtr src, int sx, int sy, int sw, int sh, uint operation);

    SafeFileHandle device;
    int endpoint;
    readonly Bitmap sample = new Bitmap(32, 18);
    readonly Timer timer = new Timer { Interval = 67 };
    readonly Label status = new Label { AutoSize = true, MaximumSize = new Size(430, 0) };
    readonly Button trial = new Button { Text = "Try for 1 minute", AutoSize = true };
    readonly Button start = new Button { Text = "Start sync", AutoSize = true };
    readonly Button stop = new Button { Text = "Stop", Enabled = false, AutoSize = true };
    readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
    bool timed;
    Color lastSent;
    double red, green, blue;
    double previousSampleTime;
    readonly ComboBox speed = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList,
        AccessibleName = "Transition speed" };
    // Seconds to cover 90% of a sustained color change, in menu order.
    static readonly double[] fadeSeconds = { 2.4, 1.2, 0.4 };

    TufAmbient()
    {
        Text = "TUF Ambient";
        AutoScaleMode = AutoScaleMode.Font;
        ClientSize = new Size(465, 170);
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        speed.Items.AddRange(new object[] { "Slow", "Normal", "Fast" });
        speed.SelectedIndex = 1;
        panel.Controls.AddRange(new Control[] { trial, start, stop,
            new Label { Text = "Transition speed", AutoSize = true }, speed, status });
        panel.SetFlowBreak(stop, true);
        panel.SetFlowBreak(speed, true);
        Controls.Add(panel);
        status.Text = "Sync the keyboard to your primary screen. Close this window to quit.";
        trial.Click += delegate { BeginSync(true); };
        start.Click += delegate { BeginSync(false); };
        stop.Click += delegate { EndSync("Stopped. Reapply your usual lighting effect in Armoury Crate."); };
        timer.Tick += delegate { TickSync(); };
        FormClosed += delegate { timer.Dispose(); if (device != null) device.Dispose(); sample.Dispose(); };
    }

    static byte[] Packet(int method, int id, byte[] payload)
    {
        using (var stream = new MemoryStream())
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(method);
            writer.Write(4 + payload.Length);
            writer.Write(id);
            writer.Write(payload);
            return stream.ToArray();
        }
    }

    int Call(int method, int id, byte[] payload)
    {
        byte[] input = Packet(method, id, payload), output = new byte[16];
        int returned;
        if (!DeviceIoControl(device, 0x0022240C, input, input.Length, output, output.Length,
            out returned, IntPtr.Zero) || returned < 4) return -1;
        return BitConverter.ToInt32(output, 0);
    }

    void BeginSync(bool oneMinute)
    {
        device = CreateFile(@"\\.\ATKACPI", 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (device.IsInvalid) { EndSync("Cannot open the ASUS System Control Interface driver."); return; }
        endpoint = 0;
        foreach (int id in new int[] { 0x00100056, 0x0010005A })
        {
            int result = Call(0x53545344, id, new byte[0]);
            if (result >= 0 && (result & 0x10000) != 0) { endpoint = id; break; }
        }
        if (endpoint == 0) { EndSync("This driver did not report a supported TUF RGB keyboard."); return; }
        timed = oneMinute;
        clock.Restart();
        lastSent = Color.Empty;
        trial.Enabled = start.Enabled = false;
        stop.Enabled = true;
        status.Text = oneMinute ? "One-minute trial running." : "Syncing your primary screen.";
        timer.Start();
    }

    void EndSync(string message)
    {
        timer.Stop();
        if (device != null) { device.Dispose(); device = null; }
        trial.Enabled = start.Enabled = true;
        stop.Enabled = false;
        status.Text = message;
    }

    static Color Average(Bitmap image)
    {
        int r = 0, g = 0, b = 0, count = image.Width * image.Height;
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
            {
                Color c = image.GetPixel(x, y);
                r += c.R; g += c.G; b += c.B;
            }
        return Color.FromArgb(r / count, g / count, b / count);
    }

    Color NextColor(Color target, double now)
    {
        double fraction = lastSent.IsEmpty ? 1 :
            1 - Math.Pow(0.1, (now - previousSampleTime) / fadeSeconds[speed.SelectedIndex]);
        previousSampleTime = now;
        red += (target.R - red) * fraction;
        green += (target.G - green) * fraction;
        blue += (target.B - blue) * fraction;
        return Color.FromArgb((int)Math.Round(red), (int)Math.Round(green), (int)Math.Round(blue));
    }

    static bool ShouldSend(Color last, Color next)
    {
        return last.IsEmpty || Math.Abs(next.R - last.R) >= 3 ||
            Math.Abs(next.G - last.G) >= 3 || Math.Abs(next.B - last.B) >= 3;
    }

    void TickSync()
    {
        if (timed && clock.Elapsed.TotalSeconds >= 60)
        { EndSync("Trial finished. Reapply your usual lighting effect in Armoury Crate."); return; }
        try
        {
            Rectangle bounds = Screen.PrimaryScreen.Bounds;
            IntPtr screen = GetDC(IntPtr.Zero);
            if (screen == IntPtr.Zero) throw new IOException("Screen capture unavailable.");
            try
            {
                using (var graphics = Graphics.FromImage(sample))
                {
                    IntPtr target = graphics.GetHdc();
                    try
                    {
                        if (!StretchBlt(target, 0, 0, sample.Width, sample.Height, screen,
                            bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x00CC0020))
                            throw new IOException("Screen capture unavailable.");
                    }
                    finally { graphics.ReleaseHdc(target); }
                }
            }
            finally { ReleaseDC(IntPtr.Zero, screen); }
            Color c = NextColor(Average(sample), clock.Elapsed.TotalSeconds);
            if (!ShouldSend(lastSent, c)) return;
            if (Call(0x53564544, endpoint, new byte[] { 0xB3, 0, c.R, c.G, c.B, 0xE1 }) != 1)
                throw new IOException("The keyboard driver rejected the temporary lighting update.");
            lastSent = c;
        }
        catch (Exception ex) { EndSync(ex.Message); }
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--self-test")
        {
            byte[] p = Packet(0x53564544, 0x00100056, new byte[] { 0xB3, 0, 1, 2, 3, 0xE1 });
            using (var app = new TufAmbient())
            {
                if (app.speed.SelectedItem.ToString() != "Normal") return 1;
                for (int preset = 0; preset < fadeSeconds.Length; preset++)
                {
                    app.speed.SelectedIndex = preset;
                    foreach (int steps in new int[] { 1, 17 })
                    {
                        app.lastSent = Color.Empty;
                        Color initial = app.NextColor(Color.Red, 0);
                        if (initial.ToArgb() != Color.Red.ToArgb()) return 1;
                        app.lastSent = initial;
                        Color result = Color.Empty;
                        for (int i = 1; i <= steps; i++)
                            result = app.NextColor(Color.Blue, fadeSeconds[preset] * i / steps);
                        if (Math.Abs(result.R - 25.5) > 1 || result.G != 0 ||
                            Math.Abs(result.B - 229.5) > 1) return 1;
                    }
                }
                app.lastSent = Color.Empty;
                Color first = app.NextColor(Color.Black, 0);
                if (!ShouldSend(app.lastSent, first)) return 1;
                app.lastSent = first;
                for (int i = 1; i <= 30; i++)
                    if (ShouldSend(app.lastSent, app.NextColor(Color.FromArgb(0, i % 3, 0), i))) return 1;
                for (int i = 1; i <= 10; i++)
                {
                    Color next = app.NextColor(Color.FromArgb(0, i, 0), 30 + i);
                    if (ShouldSend(app.lastSent, next)) app.lastSent = next;
                }
                Color final = app.lastSent;
                if (final.G < 8) return 1;
            }
            using (var pixels = new Bitmap(2, 1))
            {
                pixels.SetPixel(0, 0, Color.Red); pixels.SetPixel(1, 0, Color.Blue);
                return BitConverter.ToString(p) == "44-45-56-53-0A-00-00-00-56-00-10-00-B3-00-01-02-03-E1"
                    && Average(pixels).ToArgb() == Color.FromArgb(127, 0, 127).ToArgb() ? 0 : 1;
            }
        }
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.Run(new TufAmbient());
        return 0;
    }
}
