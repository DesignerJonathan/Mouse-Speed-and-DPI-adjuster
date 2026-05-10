param(
    [string]$ConfigPath = "$PSScriptRoot\UgreenMouseFix.config.json"
)

$ErrorActionPreference = 'Stop'
$LogPath = "$PSScriptRoot\UgreenMouseFix.log"

try {
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$source = @"
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

public static class UgreenMouseFixApp
{
    public static void Run(string configPath)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (ScalerContext context = new ScalerContext(configPath))
        {
            Application.Run(context);
        }
    }

    private sealed class ScalerContext : ApplicationContext
    {
        private readonly string configPath;
        private readonly RawInputWindow window;
        private readonly NotifyIcon tray;
        private Config config;
        private Form learnForm;
        private bool learning;
        private string status;
        private double fracX;
        private double fracY;

        public ScalerContext(string configPath)
        {
            this.configPath = configPath;
            this.config = Config.Load(configPath);
            this.status = "Starting";
            this.window = new RawInputWindow(OnRawMouse);

            this.tray = new NotifyIcon();
            this.tray.Icon = SystemIcons.Application;
            this.tray.Text = "UGREEN Mouse Fix";
            this.tray.Visible = true;
            this.tray.ContextMenuStrip = BuildMenu();
            this.tray.DoubleClick += delegate { ShowStatus(); };

            this.window.Register();
            if (String.IsNullOrWhiteSpace(config.DeviceName))
            {
                BeginLearning();
            }
            else
            {
                status = "Scaling selected mouse at " + Math.Round(config.Scale * 100) + "%";
                tray.ShowBalloonTip(2500, "UGREEN Mouse Fix", status, ToolTipIcon.Info);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tray.Visible = false;
                tray.Dispose();
                if (learnForm != null) learnForm.Dispose();
                window.Dispose();
            }
            base.Dispose(disposing);
        }

        private ContextMenuStrip BuildMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripMenuItem statusItem = new ToolStripMenuItem("Status");
            statusItem.Click += delegate { ShowStatus(); };
            menu.Items.Add(statusItem);

            ToolStripMenuItem scaleMenu = new ToolStripMenuItem("Speed");
            AddScale(scaleMenu, "35%", 0.35);
            AddScale(scaleMenu, "45%", 0.45);
            AddScale(scaleMenu, "55%", 0.55);
            AddScale(scaleMenu, "65%", 0.65);
            AddScale(scaleMenu, "75%", 0.75);
            menu.Items.Add(scaleMenu);

            ToolStripMenuItem learnItem = new ToolStripMenuItem("Choose mouse again");
            learnItem.Click += delegate { BeginLearning(); };
            menu.Items.Add(learnItem);

            ToolStripMenuItem devicesItem = new ToolStripMenuItem("Show detected devices");
            devicesItem.Click += delegate { ShowDevices(); };
            menu.Items.Add(devicesItem);

            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += delegate { ExitThread(); };
            menu.Items.Add(exitItem);
            return menu;
        }

        private void AddScale(ToolStripMenuItem parent, string label, double value)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(label);
            item.Checked = Math.Abs(config.Scale - value) < 0.001;
            item.Click += delegate
            {
                config.Scale = value;
                config.Save(configPath);
                tray.ContextMenuStrip = BuildMenu();
                status = "Scaling selected mouse at " + label;
                tray.ShowBalloonTip(1800, "UGREEN Mouse Fix", status, ToolTipIcon.Info);
            };
            parent.DropDownItems.Add(item);
        }

        private void BeginLearning()
        {
            learning = true;
            status = "Move only the UGREEN mouse now";
            tray.ShowBalloonTip(5000, "Choose mouse", "Move only the UGREEN mouse for a second. The next moving mouse will be slowed.", ToolTipIcon.Info);
            ShowLearningForm();
        }

        private void ShowLearningForm()
        {
            if (learnForm != null && !learnForm.IsDisposed)
            {
                learnForm.Activate();
                return;
            }

            Form form = new Form();
            form.Text = "UGREEN Mouse Fix";
            form.StartPosition = FormStartPosition.CenterScreen;
            form.Size = new Size(460, 220);
            form.MinimumSize = new Size(420, 200);
            form.TopMost = true;
            form.ShowInTaskbar = true;

            Label title = new Label();
            title.Text = "Move only the UGREEN mouse";
            title.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 14, FontStyle.Bold);
            title.AutoSize = false;
            title.Location = new Point(18, 18);
            title.Size = new Size(400, 32);

            Label body = new Label();
            body.Text = "The first mouse that moves will be saved and slowed. Keep your old mouse still until this window confirms the selection.";
            body.AutoSize = false;
            body.Location = new Point(20, 62);
            body.Size = new Size(400, 58);

            Label speed = new Label();
            speed.Text = "Current UGREEN speed target: " + Math.Round(config.Scale * 100) + "%";
            speed.AutoSize = false;
            speed.Location = new Point(20, 124);
            speed.Size = new Size(400, 24);

            Button cancel = new Button();
            cancel.Text = "Cancel";
            cancel.Location = new Point(335, 145);
            cancel.Size = new Size(86, 28);
            cancel.Click += delegate
            {
                learning = false;
                status = "Selection canceled";
                form.Close();
            };

            form.Controls.Add(title);
            form.Controls.Add(body);
            form.Controls.Add(speed);
            form.Controls.Add(cancel);
            form.FormClosed += delegate { if (learnForm == form) learnForm = null; };
            learnForm = form;
            form.Show();
        }

        private void OnRawMouse(string deviceName, int dx, int dy)
        {
            if (String.IsNullOrWhiteSpace(deviceName) || (dx == 0 && dy == 0))
            {
                return;
            }

            if (learning)
            {
                config.DeviceName = deviceName;
                config.Save(configPath);
                learning = false;
                fracX = 0;
                fracY = 0;
                status = "Selected mouse saved. Scaling at " + Math.Round(config.Scale * 100) + "%";
                tray.ShowBalloonTip(3500, "UGREEN Mouse Fix", status, ToolTipIcon.Info);
                if (learnForm != null && !learnForm.IsDisposed)
                {
                    MessageBox.Show(learnForm, "Saved the moving mouse. Try both mice now.", "UGREEN Mouse Fix", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    learnForm.Close();
                }
                return;
            }

            if (!String.Equals(deviceName, config.DeviceName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            double correctionX = dx * (config.Scale - 1.0) + fracX;
            double correctionY = dy * (config.Scale - 1.0) + fracY;
            int sendX = RoundTowardZero(correctionX);
            int sendY = RoundTowardZero(correctionY);
            fracX = correctionX - sendX;
            fracY = correctionY - sendY;

            if (sendX != 0 || sendY != 0)
            {
                NativeMethods.SendRelativeMouse(sendX, sendY);
            }
        }

        private static int RoundTowardZero(double value)
        {
            return value >= 0 ? (int)Math.Floor(value) : (int)Math.Ceiling(value);
        }

        private void ShowStatus()
        {
            string selected = String.IsNullOrWhiteSpace(config.DeviceName) ? "(none yet)" : Shorten(config.DeviceName);
            MessageBox.Show("Status: " + status + "\r\nSpeed: " + Math.Round(config.Scale * 100) + "%\r\nSelected device:\r\n" + selected, "UGREEN Mouse Fix", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowDevices()
        {
            List<string> devices = RawInputWindow.GetMouseDeviceNames();
            StringBuilder text = new StringBuilder();
            if (devices.Count == 0)
            {
                text.Append("No mouse devices were reported by Windows Raw Input.");
            }
            else
            {
                for (int i = 0; i < devices.Count; i++)
                {
                    text.Append(i + 1).Append(". ").Append(Shorten(devices[i])).Append("\r\n\r\n");
                }
            }
            MessageBox.Show(text.ToString(), "Detected mouse devices", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static string Shorten(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return value;
            return value.Length <= 180 ? value : value.Substring(0, 177) + "...";
        }
    }

    private sealed class Config
    {
        public string DeviceName = "";
        public double Scale = 0.45;

        public static Config Load(string path)
        {
            Config c = new Config();
            if (!File.Exists(path)) return c;
            string text = File.ReadAllText(path);
            Match device = Regex.Match(text, "\"DeviceName\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
            Match scale = Regex.Match(text, "\"Scale\"\\s*:\\s*([0-9.]+)");
            if (device.Success) c.DeviceName = Unescape(device.Groups[1].Value);
            if (scale.Success)
            {
                double parsed;
                if (Double.TryParse(scale.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out parsed))
                {
                    c.Scale = Math.Max(0.1, Math.Min(1.0, parsed));
                }
            }
            return c;
        }

        public void Save(string path)
        {
            string dir = Path.GetDirectoryName(path);
            if (!String.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            string text = "{\r\n  \"DeviceName\": \"" + Escape(DeviceName) + "\",\r\n  \"Scale\": " + Scale.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\r\n}\r\n";
            File.WriteAllText(path, text);
        }

        private static string Escape(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        private static string Unescape(string s)
        {
            return Regex.Unescape(s ?? "");
        }
    }

    private sealed class RawInputWindow : NativeWindow, IDisposable
    {
        private readonly Action<string, int, int> callback;

        public RawInputWindow(Action<string, int, int> callback)
        {
            this.callback = callback;
            CreateHandle(new CreateParams());
        }

        public void Register()
        {
            NativeMethods.RAWINPUTDEVICE[] rid = new NativeMethods.RAWINPUTDEVICE[1];
            rid[0].usUsagePage = 0x01;
            rid[0].usUsage = 0x02;
            rid[0].dwFlags = NativeMethods.RIDEV_INPUTSINK;
            rid[0].hwndTarget = this.Handle;
            if (!NativeMethods.RegisterRawInputDevices(rid, (uint)rid.Length, (uint)Marshal.SizeOf(typeof(NativeMethods.RAWINPUTDEVICE))))
            {
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
        }

        public void Dispose()
        {
            DestroyHandle();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == NativeMethods.WM_INPUT)
            {
                ProcessRawInput(m.LParam);
            }
            base.WndProc(ref m);
        }

        private void ProcessRawInput(IntPtr hRawInput)
        {
            uint size = 0;
            NativeMethods.GetRawInputData(hRawInput, NativeMethods.RID_INPUT, IntPtr.Zero, ref size, (uint)Marshal.SizeOf(typeof(NativeMethods.RAWINPUTHEADER)));
            if (size == 0) return;

            IntPtr buffer = Marshal.AllocHGlobal((int)size);
            try
            {
                uint read = NativeMethods.GetRawInputData(hRawInput, NativeMethods.RID_INPUT, buffer, ref size, (uint)Marshal.SizeOf(typeof(NativeMethods.RAWINPUTHEADER)));
                if (read != size) return;

                NativeMethods.RAWINPUT raw = (NativeMethods.RAWINPUT)Marshal.PtrToStructure(buffer, typeof(NativeMethods.RAWINPUT));
                if (raw.header.dwType != NativeMethods.RIM_TYPEMOUSE) return;
                if ((raw.mouse.usFlags & NativeMethods.MOUSE_MOVE_ABSOLUTE) != 0) return;

                string deviceName = GetDeviceName(raw.header.hDevice);
                callback(deviceName, raw.mouse.lLastX, raw.mouse.lLastY);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        private static string GetDeviceName(IntPtr device)
        {
            uint size = 0;
            NativeMethods.GetRawInputDeviceInfo(device, NativeMethods.RIDI_DEVICENAME, IntPtr.Zero, ref size);
            if (size == 0) return "";
            IntPtr buffer = Marshal.AllocHGlobal((int)size * 2);
            try
            {
                uint result = NativeMethods.GetRawInputDeviceInfo(device, NativeMethods.RIDI_DEVICENAME, buffer, ref size);
                if (result == UInt32.MaxValue) return "";
                return Marshal.PtrToStringAnsi(buffer) ?? "";
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        public static List<string> GetMouseDeviceNames()
        {
            List<string> result = new List<string>();
            uint count = 0;
            uint itemSize = (uint)Marshal.SizeOf(typeof(NativeMethods.RAWINPUTDEVICELIST));
            NativeMethods.GetRawInputDeviceList(IntPtr.Zero, ref count, itemSize);
            if (count == 0) return result;

            IntPtr buffer = Marshal.AllocHGlobal((int)(itemSize * count));
            try
            {
                uint read = NativeMethods.GetRawInputDeviceList(buffer, ref count, itemSize);
                if (read == UInt32.MaxValue) return result;
                for (int i = 0; i < count; i++)
                {
                    IntPtr ptr = new IntPtr(buffer.ToInt64() + i * itemSize);
                    NativeMethods.RAWINPUTDEVICELIST item = (NativeMethods.RAWINPUTDEVICELIST)Marshal.PtrToStructure(ptr, typeof(NativeMethods.RAWINPUTDEVICELIST));
                    if (item.dwType == NativeMethods.RIM_TYPEMOUSE)
                    {
                        string name = GetDeviceName(item.hDevice);
                        if (!String.IsNullOrWhiteSpace(name)) result.Add(name);
                    }
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
            return result;
        }
    }

    private static class NativeMethods
    {
        public const int WM_INPUT = 0x00FF;
        public const int RID_INPUT = 0x10000003;
        public const int RIDI_DEVICENAME = 0x20000007;
        public const int RIM_TYPEMOUSE = 0;
        public const int RIDEV_INPUTSINK = 0x00000100;
        public const ushort MOUSE_MOVE_ABSOLUTE = 0x0001;
        public const uint INPUT_MOUSE = 0;
        public const uint MOUSEEVENTF_MOVE = 0x0001;

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTDEVICE
        {
            public ushort usUsagePage;
            public ushort usUsage;
            public int dwFlags;
            public IntPtr hwndTarget;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTHEADER
        {
            public int dwType;
            public int dwSize;
            public IntPtr hDevice;
            public IntPtr wParam;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWMOUSE
        {
            public ushort usFlags;
            public uint ulButtons;
            public ushort usButtonFlags;
            public ushort usButtonData;
            public uint ulRawButtons;
            public int lLastX;
            public int lLastY;
            public uint ulExtraInformation;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUT
        {
            public RAWINPUTHEADER header;
            public RAWMOUSE mouse;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct RAWINPUTDEVICELIST
        {
            public IntPtr hDevice;
            public int dwType;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public MOUSEINPUT mi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool RegisterRawInputDevices([In] RAWINPUTDEVICE[] pRawInputDevices, uint uiNumDevices, uint cbSize);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetRawInputData(IntPtr hRawInput, uint uiCommand, IntPtr pData, ref uint pcbSize, uint cbSizeHeader);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetRawInputDeviceInfo(IntPtr hDevice, uint uiCommand, IntPtr pData, ref uint pcbSize);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint GetRawInputDeviceList(IntPtr pRawInputDeviceList, ref uint puiNumDevices, uint cbSize);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        public static void SendRelativeMouse(int dx, int dy)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0].type = INPUT_MOUSE;
            inputs[0].mi.dx = dx;
            inputs[0].mi.dy = dy;
            inputs[0].mi.dwFlags = MOUSEEVENTF_MOVE;
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }
    }
}
"@

Add-Type -TypeDefinition $source -ReferencedAssemblies System.Windows.Forms,System.Drawing
[UgreenMouseFixApp]::Run($ConfigPath)
}
catch {
    $message = "$(Get-Date -Format s) $($_.Exception.Message)`r`n$($_.ScriptStackTrace)`r`n"
    Add-Content -LiteralPath $LogPath -Value $message
    Add-Type -AssemblyName System.Windows.Forms
    [System.Windows.Forms.MessageBox]::Show("UGREEN Mouse Fix failed to start.`r`n`r`n$($_.Exception.Message)`r`n`r`nLog: $LogPath", "UGREEN Mouse Fix", [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Error) | Out-Null
}
