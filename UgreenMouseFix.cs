using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string configPath = Path.Combine(baseDir, "UgreenMouseFix.config.json");
        string logPath = Path.Combine(baseDir, "UgreenMouseFix.log");
        string commandPath = Path.Combine(baseDir, "UgreenMouseFix.command");
        bool showPickerOnStart = args.Length > 0 && string.Equals(args[0], "--select", StringComparison.OrdinalIgnoreCase);

        try
        {
            bool createdNew;
            using (Mutex singleInstance = new Mutex(true, "Local\\UgreenMouseFixSingleInstance", out createdNew))
            {
                if (!createdNew)
                {
                    File.WriteAllText(commandPath, "select");
                    return;
                }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ScalerContext(configPath, commandPath, showPickerOnStart));
            }
        }
        catch (Exception ex)
        {
            File.AppendAllText(logPath, DateTime.Now.ToString("s") + " " + ex + Environment.NewLine);
            MessageBox.Show("UGREEN Mouse Fix failed to start.\r\n\r\n" + ex.Message + "\r\n\r\nLog: " + logPath, "UGREEN Mouse Fix", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}

internal sealed class ScalerContext : ApplicationContext
{
    private readonly string configPath;
    private readonly string commandPath;
    private readonly string logPath;
    private readonly RawInputWindow window;
    private readonly NotifyIcon tray;
    private readonly System.Windows.Forms.Timer startupTimer;
    private readonly System.Windows.Forms.Timer commandTimer;
    private readonly Form controllerForm;
    private Config config;
    private LearnForm learnForm;
    private DevicePickerForm pickerForm;
    private CalibrationForm calibrationForm;
    private SimpleDpiForm simpleDpiForm;
    private bool learning;
    private bool simpleDpiRecording;
    private string simpleDpiDeviceName = "";
    private double simpleDpiDistance;
    private double simpleDpiTarget;
    private double simpleDpiDistanceCm;
    private bool scalingPausedForMatching;
    private int calibrationStage;
    private string calibrationDeviceName = "";
    private double calibrationDistance;
    private string status;
    private double fracX;
    private double fracY;

    public ScalerContext(string configPath, string commandPath, bool showPickerOnStart)
    {
        this.configPath = configPath;
        this.commandPath = commandPath;
        logPath = Path.Combine(Path.GetDirectoryName(configPath), "UgreenMouseFix.log");
        config = Config.Load(configPath);
        status = "Starting";
        window = new RawInputWindow(OnRawMouse);

        tray = new NotifyIcon();
        string iconPath = Path.Combine(Path.GetDirectoryName(configPath), "UgreenMouseFix.ico");
        tray.Icon = File.Exists(iconPath) ? new Icon(iconPath) : SystemIcons.Application;
        tray.Text = "UGREEN Mouse Fix";
        tray.Visible = true;
        tray.ContextMenuStrip = BuildMenu();
        tray.DoubleClick += delegate { ShowStatus(); };

        controllerForm = new Form();
        controllerForm.Text = "UGREEN Mouse Fix Controller";
        controllerForm.ShowInTaskbar = false;
        controllerForm.StartPosition = FormStartPosition.Manual;
        controllerForm.Size = new Size(1, 1);
        controllerForm.Location = new Point(-32000, -32000);
        controllerForm.Shown += delegate { controllerForm.Hide(); };
        MainForm = controllerForm;
        controllerForm.Show();

        window.Register();

        startupTimer = new System.Windows.Forms.Timer();
        startupTimer.Interval = 500;
        startupTimer.Tick += delegate
        {
            startupTimer.Stop();
            if (showPickerOnStart || string.IsNullOrWhiteSpace(config.DeviceName))
            {
                ShowSimpleDpiForm();
            }
            else
            {
                status = "Scaling selected mouse at " + Math.Round(config.Scale * 100) + "%";
                tray.ShowBalloonTip(2500, "UGREEN Mouse Fix", status, ToolTipIcon.Info);
            }
        };
        startupTimer.Start();

        commandTimer = new System.Windows.Forms.Timer();
        commandTimer.Interval = 500;
        commandTimer.Tick += delegate { CheckCommandFile(); };
        commandTimer.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            startupTimer.Dispose();
            commandTimer.Dispose();
            controllerForm.Dispose();
            tray.Visible = false;
            tray.Dispose();
            if (learnForm != null) learnForm.Dispose();
            if (pickerForm != null) pickerForm.Dispose();
            if (calibrationForm != null) calibrationForm.Dispose();
            if (simpleDpiForm != null) simpleDpiForm.Dispose();
            window.Dispose();
        }
        base.Dispose(disposing);
    }

    protected override void ExitThreadCore()
    {
        if (learnForm != null && !learnForm.IsDisposed)
        {
            learnForm.Close();
        }
        if (pickerForm != null && !pickerForm.IsDisposed)
        {
            pickerForm.Close();
        }
        if (calibrationForm != null && !calibrationForm.IsDisposed)
        {
            calibrationForm.Close();
        }
        if (simpleDpiForm != null && !simpleDpiForm.IsDisposed)
        {
            simpleDpiForm.Close();
        }
        base.ExitThreadCore();
    }

    private void Log(string message)
    {
        try
        {
            File.AppendAllText(logPath, DateTime.Now.ToString("s") + " " + message + Environment.NewLine);
        }
        catch
        {
        }
    }

    private void CheckCommandFile()
    {
        try
        {
            if (!File.Exists(commandPath))
            {
                return;
            }

            string command = File.ReadAllText(commandPath).Trim();
            File.Delete(commandPath);
            if (string.Equals(command, "select", StringComparison.OrdinalIgnoreCase))
            {
                ShowSimpleDpiForm();
            }
        }
        catch (Exception ex)
        {
            Log("Command check failed: " + ex.Message);
        }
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

        ToolStripMenuItem selectItem = new ToolStripMenuItem("Select mouse...");
        selectItem.Click += delegate { ShowDevicePicker(); };
        menu.Items.Add(selectItem);

        ToolStripMenuItem dpiItem = new ToolStripMenuItem("Set target DPI...");
        dpiItem.Click += delegate { ShowSimpleDpiForm(); };
        menu.Items.Add(dpiItem);

        ToolStripMenuItem learnItem = new ToolStripMenuItem("Detect mouse by movement");
        learnItem.Click += delegate { BeginLearning(); };
        menu.Items.Add(learnItem);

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
        Log("BeginLearning");
        if (pickerForm != null && !pickerForm.IsDisposed)
        {
            pickerForm.Close();
        }
        learning = true;
        status = "Move only the UGREEN mouse now";
        ShowLearningForm();
    }

    private void ShowLearningForm()
    {
        if (learnForm != null && !learnForm.IsDisposed)
        {
            learnForm.Activate();
            return;
        }

        learnForm = new LearnForm(config.Scale);
        learnForm.CancelRequested += delegate
        {
            learning = false;
            status = "Selection canceled";
        };
        learnForm.FormClosed += delegate { learnForm = null; };
        learnForm.Show();
        learnForm.WindowState = FormWindowState.Normal;
        learnForm.BringToFront();
        learnForm.Activate();
        Log("LearnForm shown. Visible=" + learnForm.Visible + " Handle=" + learnForm.Handle);
    }

    private void ShowDevicePicker()
    {
        learning = false;

        if (learnForm != null && !learnForm.IsDisposed)
        {
            learnForm.Close();
        }

        if (pickerForm != null && !pickerForm.IsDisposed)
        {
            pickerForm.LoadDevices(RawInputWindow.GetMouseDeviceNames(), config.DeviceName);
            pickerForm.Activate();
            return;
        }

        pickerForm = new DevicePickerForm(config.DeviceName);
        pickerForm.DeviceChosen += delegate(object sender, DeviceChosenEventArgs e)
        {
            SelectDevice(e.DeviceName);
            if (pickerForm != null && !pickerForm.IsDisposed)
            {
                pickerForm.ShowSaved();
            }
        };
        pickerForm.DetectRequested += delegate { BeginLearning(); };
        pickerForm.FormClosed += delegate { pickerForm = null; };
        pickerForm.LoadDevices(RawInputWindow.GetMouseDeviceNames(), config.DeviceName);
        pickerForm.Show();
        pickerForm.WindowState = FormWindowState.Normal;
        pickerForm.BringToFront();
        pickerForm.Activate();
        Log("DevicePicker shown. Visible=" + pickerForm.Visible + " Handle=" + pickerForm.Handle);
    }

    private void SelectDevice(string deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            return;
        }

        config.DeviceName = deviceName;
        config.Save(configPath);
        fracX = 0;
        fracY = 0;
        status = "Selected mouse saved. Scaling at " + Math.Round(config.Scale * 100) + "%";
        tray.ShowBalloonTip(2500, "UGREEN Mouse Fix", status, ToolTipIcon.Info);
    }

    private void ShowSimpleDpiForm()
    {
        learning = false;
        scalingPausedForMatching = true;
        status = "Scaling paused while setting target DPI";

        if (learnForm != null && !learnForm.IsDisposed) learnForm.Close();
        if (pickerForm != null && !pickerForm.IsDisposed) pickerForm.Close();
        if (calibrationForm != null && !calibrationForm.IsDisposed) calibrationForm.Close();

        if (simpleDpiForm != null && !simpleDpiForm.IsDisposed)
        {
            simpleDpiForm.LoadDevices(RawInputWindow.GetMouseDeviceNames(), config.DeviceName);
            simpleDpiForm.Activate();
            return;
        }

        simpleDpiForm = new SimpleDpiForm();
        simpleDpiForm.MeasureRequested += delegate(object sender, SimpleDpiMeasureEventArgs e)
        {
            simpleDpiRecording = true;
            simpleDpiDeviceName = e.DeviceName;
            simpleDpiTarget = e.TargetDpi;
            simpleDpiDistanceCm = e.DistanceCm;
            simpleDpiDistance = 0;
            simpleDpiForm.SetRecording(0);
        };
        simpleDpiForm.MeasureFinished += delegate
        {
            FinishSimpleDpiMeasurement();
        };
        simpleDpiForm.FormClosed += delegate
        {
            simpleDpiRecording = false;
            simpleDpiDeviceName = "";
            scalingPausedForMatching = false;
            status = "Scaling selected mouse at " + Math.Round(config.Scale * 100) + "%";
            simpleDpiForm = null;
        };
        simpleDpiForm.LoadDevices(RawInputWindow.GetMouseDeviceNames(), config.DeviceName);
        simpleDpiForm.Show();
        simpleDpiForm.WindowState = FormWindowState.Normal;
        simpleDpiForm.BringToFront();
        simpleDpiForm.Activate();
        Log("SimpleDpiForm shown. Visible=" + simpleDpiForm.Visible + " Handle=" + simpleDpiForm.Handle);
    }

    private void FinishSimpleDpiMeasurement()
    {
        simpleDpiRecording = false;
        double measuredDpi = CountsToDpi(simpleDpiDistance, simpleDpiDistanceCm);
        double scale = measuredDpi <= 0 ? 1.0 : Math.Max(0.1, Math.Min(1.0, simpleDpiTarget / measuredDpi));
        ApplyCalibration(simpleDpiDeviceName, "Target " + Math.Round(simpleDpiTarget) + " DPI", scale);
        if (simpleDpiForm != null && !simpleDpiForm.IsDisposed)
        {
            simpleDpiForm.SetResult(measuredDpi, scale);
        }
    }

    private static double CountsToDpi(double counts, double distanceCm)
    {
        double inches = distanceCm / 2.54;
        if (inches <= 0) return 0;
        return counts / inches;
    }
    private void ShowCalibrationForm()
    {
        learning = false;
        StopCalibrationCapture();
        scalingPausedForMatching = true;
        status = "Scaling paused while matching";

        if (learnForm != null && !learnForm.IsDisposed)
        {
            learnForm.Close();
        }

        if (calibrationForm != null && !calibrationForm.IsDisposed)
        {
            calibrationForm.LoadDevices(RawInputWindow.GetMouseDeviceNames(), config.DeviceName, config.MatchDeviceName);
            calibrationForm.Activate();
            return;
        }

        calibrationForm = new CalibrationForm();
        calibrationForm.RecordRequested += delegate(object sender, CalibrationRecordEventArgs e)
        {
            calibrationStage = e.Stage;
            calibrationDeviceName = e.DeviceName;
            calibrationDistance = 0;
            calibrationForm.SetRecording(calibrationStage, calibrationDistance);
        };
        calibrationForm.StopRequested += delegate { StopCalibrationCapture(); };
        calibrationForm.ApplyRequested += delegate(object sender, CalibrationApplyEventArgs e)
        {
            ApplyCalibration(e.TargetDeviceName, e.ReferenceDeviceName, e.Scale);
        };
        calibrationForm.FormClosed += delegate
        {
            StopCalibrationCapture();
            scalingPausedForMatching = false;
            status = "Scaling selected mouse at " + Math.Round(config.Scale * 100) + "%";
            calibrationForm = null;
        };
        calibrationForm.LoadDevices(RawInputWindow.GetMouseDeviceNames(), config.DeviceName, config.MatchDeviceName);
        calibrationForm.Show();
        calibrationForm.WindowState = FormWindowState.Normal;
        calibrationForm.BringToFront();
        calibrationForm.Activate();
        Log("CalibrationForm shown. Visible=" + calibrationForm.Visible + " Handle=" + calibrationForm.Handle);
    }

    private void StopCalibrationCapture()
    {
        calibrationStage = 0;
        calibrationDeviceName = "";
        calibrationDistance = 0;
        if (calibrationForm != null && !calibrationForm.IsDisposed)
        {
            calibrationForm.SetIdle();
        }
    }

    private void ApplyCalibration(string targetDeviceName, string referenceDeviceName, double scale)
    {
        if (string.IsNullOrWhiteSpace(targetDeviceName) || string.IsNullOrWhiteSpace(referenceDeviceName))
        {
            return;
        }

        config.DeviceName = targetDeviceName;
        config.MatchDeviceName = referenceDeviceName;
        config.Scale = Math.Max(0.1, Math.Min(1.0, scale));
        config.Save(configPath);
        fracX = 0;
        fracY = 0;
        tray.ContextMenuStrip = BuildMenu();
        status = "Matched selected mouse at " + Math.Round(config.Scale * 100) + "%";
        tray.ShowBalloonTip(3000, "UGREEN Mouse Fix", status, ToolTipIcon.Info);
    }

    private void OnRawMouse(string deviceName, int dx, int dy)
    {
        if (string.IsNullOrWhiteSpace(deviceName) || (dx == 0 && dy == 0))
        {
            return;
        }

        if (simpleDpiRecording)
        {
            if (string.Equals(deviceName, simpleDpiDeviceName, StringComparison.OrdinalIgnoreCase))
            {
                simpleDpiDistance += Math.Sqrt((double)dx * dx + (double)dy * dy);
                if (simpleDpiForm != null && !simpleDpiForm.IsDisposed)
                {
                    simpleDpiForm.SetRecording(simpleDpiDistance);
                }
            }
            return;
        }
        if (calibrationStage != 0)
        {
            if (string.Equals(deviceName, calibrationDeviceName, StringComparison.OrdinalIgnoreCase))
            {
                calibrationDistance += Math.Sqrt((double)dx * dx + (double)dy * dy);
                if (calibrationForm != null && !calibrationForm.IsDisposed)
                {
                    calibrationForm.SetRecording(calibrationStage, calibrationDistance);
                }
            }
            return;
        }

        if (scalingPausedForMatching)
        {
            return;
        }

        if (learning)
        {
            SelectDevice(deviceName);
            learning = false;

            if (learnForm != null && !learnForm.IsDisposed)
            {
                learnForm.ShowSaved();
            }
            tray.ShowBalloonTip(2500, "UGREEN Mouse Fix", status, ToolTipIcon.Info);
            return;
        }

        if (!string.Equals(deviceName, config.DeviceName, StringComparison.OrdinalIgnoreCase))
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
        string selected = string.IsNullOrWhiteSpace(config.DeviceName) ? "(none yet)" : Shorten(config.DeviceName);
        MessageBox.Show("Status: " + status + "\r\nSpeed: " + Math.Round(config.Scale * 100) + "%\r\nSelected device:\r\n" + selected, "UGREEN Mouse Fix", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private static string Shorten(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        return value.Length <= 180 ? value : value.Substring(0, 177) + "...";
    }
}

internal sealed class SimpleDpiMeasureEventArgs : EventArgs
{
    public readonly string DeviceName;
    public readonly double TargetDpi;
    public readonly double DistanceCm;

    public SimpleDpiMeasureEventArgs(string deviceName, double targetDpi, double distanceCm)
    {
        DeviceName = deviceName;
        TargetDpi = targetDpi;
        DistanceCm = distanceCm;
    }
}

internal sealed class SimpleDpiForm : Form
{
    private readonly ComboBox mouseCombo;
    private readonly NumericUpDown targetDpi;
    private readonly NumericUpDown distanceCm;
    private readonly Label status;
    private readonly Button measure;
    private readonly Button close;
    private readonly System.Windows.Forms.Timer measureTimer;
    private int secondsLeft;

    public event EventHandler<SimpleDpiMeasureEventArgs> MeasureRequested;
    public event EventHandler MeasureFinished;

    public SimpleDpiForm()
    {
        Text = "Set Target DPI";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(620, 300);
        MinimumSize = new Size(560, 270);
        TopMost = true;
        ShowInTaskbar = true;

        Label title = new Label();
        title.Text = "Set a fixed DPI feel";
        title.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 13, FontStyle.Bold);
        title.Location = new Point(16, 14);
        title.Size = new Size(540, 28);

        Label help = new Label();
        help.Text = "Choose a mouse and target DPI. Current slowdown is paused here. Press measure, then move that mouse across the measured distance while the timer runs.";
        help.Location = new Point(18, 48);
        help.Size = new Size(560, 44);

        Label mouseLabel = new Label();
        mouseLabel.Text = "Mouse";
        mouseLabel.Location = new Point(20, 105);
        mouseLabel.Size = new Size(110, 22);

        mouseCombo = new ComboBox();
        mouseCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        mouseCombo.Location = new Point(135, 102);
        mouseCombo.Size = new Size(430, 24);

        Label dpiLabel = new Label();
        dpiLabel.Text = "Target DPI";
        dpiLabel.Location = new Point(20, 140);
        dpiLabel.Size = new Size(110, 22);

        targetDpi = new NumericUpDown();
        targetDpi.Minimum = 100;
        targetDpi.Maximum = 12000;
        targetDpi.Increment = 50;
        targetDpi.Value = 800;
        targetDpi.Location = new Point(135, 138);
        targetDpi.Size = new Size(95, 24);

        Label distanceLabel = new Label();
        distanceLabel.Text = "Move distance";
        distanceLabel.Location = new Point(255, 140);
        distanceLabel.Size = new Size(100, 22);

        distanceCm = new NumericUpDown();
        distanceCm.DecimalPlaces = 1;
        distanceCm.Minimum = 1;
        distanceCm.Maximum = 100;
        distanceCm.Value = 10;
        distanceCm.Location = new Point(360, 138);
        distanceCm.Size = new Size(80, 24);

        Label cmLabel = new Label();
        cmLabel.Text = "cm";
        cmLabel.Location = new Point(446, 140);
        cmLabel.Size = new Size(40, 22);

        status = new Label();
        status.Text = "Ready.";
        status.Location = new Point(20, 180);
        status.Size = new Size(550, 34);

        measure = new Button();
        measure.Text = "Measure and apply";
        measure.Location = new Point(350, 222);
        measure.Size = new Size(125, 28);
        measure.Click += delegate { StartMeasure(); };

        close = new Button();
        close.Text = "Close";
        close.Location = new Point(485, 222);
        close.Size = new Size(86, 28);
        close.Click += delegate { Close(); };

        measureTimer = new System.Windows.Forms.Timer();
        measureTimer.Interval = 1000;
        measureTimer.Tick += delegate
        {
            secondsLeft--;
            if (secondsLeft <= 0)
            {
                measureTimer.Stop();
                SetBusy(false);
                if (MeasureFinished != null) MeasureFinished(this, EventArgs.Empty);
            }
            else
            {
                status.Text = "Measuring... " + secondsLeft + " seconds left. Keep moving across the measured distance.";
            }
        };

        Controls.Add(title);
        Controls.Add(help);
        Controls.Add(mouseLabel);
        Controls.Add(mouseCombo);
        Controls.Add(dpiLabel);
        Controls.Add(targetDpi);
        Controls.Add(distanceLabel);
        Controls.Add(distanceCm);
        Controls.Add(cmLabel);
        Controls.Add(status);
        Controls.Add(measure);
        Controls.Add(close);
    }

    public void LoadDevices(List<string> deviceNames, string currentDevice)
    {
        mouseCombo.Items.Clear();
        for (int i = 0; i < deviceNames.Count; i++)
        {
            mouseCombo.Items.Add(new SimpleDeviceItem(deviceNames[i], i + 1));
            if (string.Equals(deviceNames[i], currentDevice, StringComparison.OrdinalIgnoreCase))
            {
                mouseCombo.SelectedIndex = i;
            }
        }
        if (mouseCombo.SelectedIndex < 0 && mouseCombo.Items.Count > 0) mouseCombo.SelectedIndex = 0;
        measure.Enabled = mouseCombo.Items.Count > 0;
    }

    public void SetRecording(double counts)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action<double>(SetRecording), counts);
            return;
        }
        status.Text = "Measuring... raw movement " + Math.Round(counts) + " counts.";
    }

    public void SetResult(double measuredDpi, double scale)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action<double, double>(SetResult), measuredDpi, scale);
            return;
        }
        status.Text = "Saved. Estimated " + Math.Round(measuredDpi) + " DPI, applying " + Math.Round(scale * 100) + "% for target " + Math.Round((double)targetDpi.Value) + " DPI.";
    }

    private void StartMeasure()
    {
        SimpleDeviceItem item = mouseCombo.SelectedItem as SimpleDeviceItem;
        if (item == null)
        {
            MessageBox.Show(this, "Choose a mouse first.", "UGREEN Mouse Fix", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        SetBusy(true);
        secondsLeft = 5;
        status.Text = "Measuring... 5 seconds left. Move the mouse about " + distanceCm.Value + " cm.";
        if (MeasureRequested != null) MeasureRequested(this, new SimpleDpiMeasureEventArgs(item.DeviceName, (double)targetDpi.Value, (double)distanceCm.Value));
        measureTimer.Start();
    }

    private void SetBusy(bool busy)
    {
        mouseCombo.Enabled = !busy;
        targetDpi.Enabled = !busy;
        distanceCm.Enabled = !busy;
        measure.Enabled = !busy;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) measureTimer.Dispose();
        base.Dispose(disposing);
    }

    private sealed class SimpleDeviceItem
    {
        public readonly string DeviceName;
        private readonly int number;

        public SimpleDeviceItem(string deviceName, int number)
        {
            DeviceName = deviceName;
            this.number = number;
        }

        public override string ToString()
        {
            return number + ". " + DeviceName;
        }
    }
}
internal sealed class DeviceChosenEventArgs : EventArgs
{
    public readonly string DeviceName;

    public DeviceChosenEventArgs(string deviceName)
    {
        DeviceName = deviceName;
    }
}

internal sealed class DevicePickerForm : Form
{
    private readonly ListBox devicesList;
    private readonly Label status;
    private readonly Button apply;
    private readonly Button refresh;
    private readonly Button detect;
    private readonly Button close;
    private string currentDeviceName;

    public event EventHandler<DeviceChosenEventArgs> DeviceChosen;
    public event EventHandler DetectRequested;

    public DevicePickerForm(string currentDeviceName)
    {
        this.currentDeviceName = currentDeviceName ?? "";

        Text = "Select Mouse";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(700, 390);
        MinimumSize = new Size(620, 330);
        TopMost = true;
        ShowInTaskbar = true;

        Label title = new Label();
        title.Text = "Select the mouse to slow";
        title.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 13, FontStyle.Bold);
        title.AutoSize = false;
        title.Location = new Point(16, 14);
        title.Size = new Size(620, 28);

        Label help = new Label();
        help.Text = "Choose the device that should get the slower speed setting. If the names look too similar, use Detect by movement.";
        help.AutoSize = false;
        help.Location = new Point(18, 48);
        help.Size = new Size(640, 38);

        devicesList = new ListBox();
        devicesList.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        devicesList.Location = new Point(20, 90);
        devicesList.Size = new Size(640, 170);
        devicesList.HorizontalScrollbar = true;
        devicesList.DoubleClick += delegate { ApplySelected(); };
        devicesList.SelectedIndexChanged += delegate { UpdateApplyState(); };

        status = new Label();
        status.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
        status.AutoSize = false;
        status.Location = new Point(20, 267);
        status.Size = new Size(640, 24);

        apply = new Button();
        apply.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        apply.Text = "Apply to selected";
        apply.Location = new Point(376, 304);
        apply.Size = new Size(116, 28);
        apply.Click += delegate { ApplySelected(); };

        refresh = new Button();
        refresh.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        refresh.Text = "Refresh";
        refresh.Location = new Point(20, 304);
        refresh.Size = new Size(86, 28);
        refresh.Click += delegate { LoadDevices(RawInputWindow.GetMouseDeviceNames(), currentDeviceName); };

        detect = new Button();
        detect.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        detect.Text = "Detect by movement";
        detect.Location = new Point(116, 304);
        detect.Size = new Size(130, 28);
        detect.Click += delegate
        {
            if (DetectRequested != null) DetectRequested(this, EventArgs.Empty);
        };

        close = new Button();
        close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        close.Text = "Close";
        close.Location = new Point(502, 304);
        close.Size = new Size(86, 28);
        close.Click += delegate { Close(); };

        Controls.Add(title);
        Controls.Add(help);
        Controls.Add(devicesList);
        Controls.Add(status);
        Controls.Add(refresh);
        Controls.Add(detect);
        Controls.Add(apply);
        Controls.Add(close);
    }

    public void LoadDevices(List<string> deviceNames, string currentDevice)
    {
        currentDeviceName = currentDevice ?? "";
        devicesList.Items.Clear();

        for (int i = 0; i < deviceNames.Count; i++)
        {
            DeviceListItem item = new DeviceListItem(deviceNames[i], i + 1, string.Equals(deviceNames[i], currentDeviceName, StringComparison.OrdinalIgnoreCase));
            devicesList.Items.Add(item);
            if (item.IsCurrent)
            {
                devicesList.SelectedItem = item;
            }
        }

        if (devicesList.Items.Count > 0 && devicesList.SelectedIndex < 0)
        {
            devicesList.SelectedIndex = 0;
        }

        if (devicesList.Items.Count == 0)
        {
            status.Text = "No mouse devices were reported by Windows yet.";
        }
        else if (string.IsNullOrWhiteSpace(currentDeviceName))
        {
            status.Text = "No mouse selected yet.";
        }
        else
        {
            status.Text = "Current selected mouse is marked with (current).";
        }

        UpdateApplyState();
    }

    public void ShowSaved()
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action(ShowSaved));
            return;
        }

        status.Text = "Saved. The selected mouse now uses the slower speed.";
    }

    private void ApplySelected()
    {
        DeviceListItem item = devicesList.SelectedItem as DeviceListItem;
        if (item == null)
        {
            return;
        }

        currentDeviceName = item.DeviceName;
        if (DeviceChosen != null) DeviceChosen(this, new DeviceChosenEventArgs(item.DeviceName));
        LoadDevices(RawInputWindow.GetMouseDeviceNames(), currentDeviceName);
    }

    private void UpdateApplyState()
    {
        apply.Enabled = devicesList.SelectedItem != null;
    }

    private sealed class DeviceListItem
    {
        public readonly string DeviceName;
        public readonly bool IsCurrent;
        private readonly int number;

        public DeviceListItem(string deviceName, int number, bool isCurrent)
        {
            DeviceName = deviceName;
            this.number = number;
            IsCurrent = isCurrent;
        }

        public override string ToString()
        {
            string suffix = IsCurrent ? " (current)" : "";
            return number + ". " + DeviceName + suffix;
        }
    }
}

internal sealed class CalibrationRecordEventArgs : EventArgs
{
    public readonly int Stage;
    public readonly string DeviceName;

    public CalibrationRecordEventArgs(int stage, string deviceName)
    {
        Stage = stage;
        DeviceName = deviceName;
    }
}

internal sealed class CalibrationApplyEventArgs : EventArgs
{
    public readonly string TargetDeviceName;
    public readonly string ReferenceDeviceName;
    public readonly double Scale;

    public CalibrationApplyEventArgs(string targetDeviceName, string referenceDeviceName, double scale)
    {
        TargetDeviceName = targetDeviceName;
        ReferenceDeviceName = referenceDeviceName;
        Scale = scale;
    }
}

internal sealed class CalibrationForm : Form
{
    private readonly ComboBox targetCombo;
    private readonly ComboBox referenceCombo;
    private readonly NumericUpDown distanceCm;
    private readonly NumericUpDown manualTargetDpi;
    private readonly Label referenceValue;
    private readonly Label targetValue;
    private readonly Label result;
    private readonly Button recordReference;
    private readonly Button recordTarget;
    private readonly Button stop;
    private readonly Button apply;
    private readonly Button applyManual;
    private readonly Button refresh;
    private readonly Button close;
    private double referenceDistance;
    private double targetDistance;

    public event EventHandler<CalibrationRecordEventArgs> RecordRequested;
    public event EventHandler StopRequested;
    public event EventHandler<CalibrationApplyEventArgs> ApplyRequested;

    public CalibrationForm()
    {
        Text = "Match Mouse DPI";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(760, 500);
        MinimumSize = new Size(700, 460);
        TopMost = true;
        ShowInTaskbar = true;

        Label title = new Label();
        title.Text = "Estimate DPI and match speed";
        title.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 13, FontStyle.Bold);
        title.AutoSize = false;
        title.Location = new Point(16, 14);
        title.Size = new Size(680, 28);

        Label help = new Label();
        help.Text = "Windows does not report most mouse DPI directly, so this estimates it from movement. The current slowdown is paused while this window is open.";
        help.AutoSize = false;
        help.Location = new Point(18, 46);
        help.Size = new Size(700, 50);

        Label targetLabel = new Label();
        targetLabel.Text = "Mouse to adjust";
        targetLabel.Location = new Point(20, 106);
        targetLabel.Size = new Size(140, 22);

        targetCombo = new ComboBox();
        targetCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        targetCombo.Location = new Point(170, 104);
        targetCombo.Size = new Size(540, 24);
        targetCombo.SelectedIndexChanged += delegate { UpdateResult(); };

        Label referenceLabel = new Label();
        referenceLabel.Text = "Mouse to match";
        referenceLabel.Location = new Point(20, 140);
        referenceLabel.Size = new Size(140, 22);

        referenceCombo = new ComboBox();
        referenceCombo.DropDownStyle = ComboBoxStyle.DropDownList;
        referenceCombo.Location = new Point(170, 138);
        referenceCombo.Size = new Size(540, 24);
        referenceCombo.SelectedIndexChanged += delegate { UpdateResult(); };

        Label distanceLabel = new Label();
        distanceLabel.Text = "Measured move";
        distanceLabel.Location = new Point(20, 174);
        distanceLabel.Size = new Size(140, 22);

        distanceCm = new NumericUpDown();
        distanceCm.DecimalPlaces = 1;
        distanceCm.Minimum = 1;
        distanceCm.Maximum = 100;
        distanceCm.Value = 10;
        distanceCm.Increment = 1;
        distanceCm.Location = new Point(170, 172);
        distanceCm.Size = new Size(80, 24);
        distanceCm.ValueChanged += delegate { UpdateResult(); };

        Label cmLabel = new Label();
        cmLabel.Text = "cm";
        cmLabel.Location = new Point(256, 174);
        cmLabel.Size = new Size(40, 22);

        recordReference = new Button();
        recordReference.Text = "Record old mouse";
        recordReference.Location = new Point(20, 214);
        recordReference.Size = new Size(150, 30);
        recordReference.Click += delegate { BeginRecording(1); };

        referenceValue = new Label();
        referenceValue.Text = "Old mouse DPI: not measured";
        referenceValue.Location = new Point(184, 220);
        referenceValue.Size = new Size(520, 22);

        recordTarget = new Button();
        recordTarget.Text = "Record UGREEN";
        recordTarget.Location = new Point(20, 256);
        recordTarget.Size = new Size(150, 30);
        recordTarget.Click += delegate { BeginRecording(2); };

        targetValue = new Label();
        targetValue.Text = "UGREEN DPI: not measured";
        targetValue.Location = new Point(184, 262);
        targetValue.Size = new Size(520, 22);

        stop = new Button();
        stop.Text = "Stop recording";
        stop.Location = new Point(20, 300);
        stop.Size = new Size(150, 30);
        stop.Enabled = false;
        stop.Click += delegate
        {
            if (StopRequested != null) StopRequested(this, EventArgs.Empty);
        };

        result = new Label();
        result.Text = "Result: measure the UGREEN mouse, then either measure the old mouse or type a target DPI.";
        result.Location = new Point(184, 304);
        result.Size = new Size(520, 44);

        Label manualLabel = new Label();
        manualLabel.Text = "Manual target DPI";
        manualLabel.Location = new Point(20, 354);
        manualLabel.Size = new Size(140, 22);

        manualTargetDpi = new NumericUpDown();
        manualTargetDpi.Minimum = 100;
        manualTargetDpi.Maximum = 12000;
        manualTargetDpi.Increment = 50;
        manualTargetDpi.Value = 800;
        manualTargetDpi.Location = new Point(170, 352);
        manualTargetDpi.Size = new Size(90, 24);
        manualTargetDpi.ValueChanged += delegate { UpdateResult(); };

        applyManual = new Button();
        applyManual.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        applyManual.Text = "Apply target DPI";
        applyManual.Location = new Point(278, 350);
        applyManual.Size = new Size(120, 28);
        applyManual.Enabled = false;
        applyManual.Click += delegate
        {
            double scale = CalculateManualScale();
            if (ApplyRequested != null) ApplyRequested(this, new CalibrationApplyEventArgs(SelectedTargetName(), "Manual target DPI", scale));
            result.Text = "Saved: UGREEN scaled to about " + Math.Round((double)manualTargetDpi.Value) + " DPI.";
        };

        refresh = new Button();
        refresh.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;
        refresh.Text = "Refresh";
        refresh.Location = new Point(20, 410);
        refresh.Size = new Size(86, 28);
        refresh.Click += delegate { LoadDevices(RawInputWindow.GetMouseDeviceNames(), SelectedTargetName(), SelectedReferenceName()); };

        apply = new Button();
        apply.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        apply.Text = "Apply old mouse DPI";
        apply.Location = new Point(486, 410);
        apply.Size = new Size(140, 28);
        apply.Enabled = false;
        apply.Click += delegate
        {
            double scale = CalculateScale();
            if (ApplyRequested != null) ApplyRequested(this, new CalibrationApplyEventArgs(SelectedTargetName(), SelectedReferenceName(), scale));
            result.Text = "Saved scale: " + Math.Round(scale * 100) + "%";
        };

        close = new Button();
        close.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        close.Text = "Close";
        close.Location = new Point(636, 410);
        close.Size = new Size(86, 28);
        close.Click += delegate { Close(); };

        Controls.Add(title);
        Controls.Add(help);
        Controls.Add(targetLabel);
        Controls.Add(targetCombo);
        Controls.Add(referenceLabel);
        Controls.Add(referenceCombo);
        Controls.Add(distanceLabel);
        Controls.Add(distanceCm);
        Controls.Add(cmLabel);
        Controls.Add(recordReference);
        Controls.Add(referenceValue);
        Controls.Add(recordTarget);
        Controls.Add(targetValue);
        Controls.Add(stop);
        Controls.Add(result);
        Controls.Add(manualLabel);
        Controls.Add(manualTargetDpi);
        Controls.Add(applyManual);
        Controls.Add(refresh);
        Controls.Add(apply);
        Controls.Add(close);
    }

    public void LoadDevices(List<string> deviceNames, string currentTarget, string currentReference)
    {
        targetCombo.Items.Clear();
        referenceCombo.Items.Clear();

        for (int i = 0; i < deviceNames.Count; i++)
        {
            targetCombo.Items.Add(new CalibrationDeviceItem(deviceNames[i], i + 1));
            referenceCombo.Items.Add(new CalibrationDeviceItem(deviceNames[i], i + 1));
        }

        SelectComboItem(targetCombo, currentTarget);
        SelectComboItem(referenceCombo, currentReference);

        if (targetCombo.SelectedIndex < 0 && targetCombo.Items.Count > 0) targetCombo.SelectedIndex = 0;
        if (referenceCombo.SelectedIndex < 0 && referenceCombo.Items.Count > 1) referenceCombo.SelectedIndex = 1;
        if (referenceCombo.SelectedIndex < 0 && referenceCombo.Items.Count > 0) referenceCombo.SelectedIndex = 0;

        UpdateResult();
    }

    public void SetRecording(int stage, double distance)
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action<int, double>(SetRecording), stage, distance);
            return;
        }

        stop.Enabled = true;
        recordReference.Enabled = false;
        recordTarget.Enabled = false;
        targetCombo.Enabled = false;
        referenceCombo.Enabled = false;
        distanceCm.Enabled = false;

        if (stage == 1)
        {
            referenceDistance = distance;
            referenceValue.Text = "Old mouse DPI: about " + Math.Round(CountsToDpi(referenceDistance)) + " DPI";
        }
        else
        {
            targetDistance = distance;
            targetValue.Text = "UGREEN DPI: about " + Math.Round(CountsToDpi(targetDistance)) + " DPI";
        }

        UpdateResult();
    }

    public void SetIdle()
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action(SetIdle));
            return;
        }

        stop.Enabled = false;
        recordReference.Enabled = true;
        recordTarget.Enabled = true;
        targetCombo.Enabled = true;
        referenceCombo.Enabled = true;
        distanceCm.Enabled = true;
        UpdateResult();
    }

    private void BeginRecording(int stage)
    {
        string deviceName = stage == 1 ? SelectedReferenceName() : SelectedTargetName();
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            MessageBox.Show(this, "Select a mouse first.", "UGREEN Mouse Fix", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (stage == 1)
        {
            referenceDistance = 0;
            referenceValue.Text = "Old mouse DPI: recording...";
        }
        else
        {
            targetDistance = 0;
            targetValue.Text = "UGREEN DPI: recording...";
        }

        if (RecordRequested != null) RecordRequested(this, new CalibrationRecordEventArgs(stage, deviceName));
    }

    private void UpdateResult()
    {
        bool sameDevice = string.Equals(SelectedTargetName(), SelectedReferenceName(), StringComparison.OrdinalIgnoreCase);
        bool usable = referenceDistance > 0 && targetDistance > 0 && !sameDevice;
        applyManual.Enabled = targetDistance > 0;
        if (sameDevice)
        {
            result.Text = "Result: choose two different devices.";
            apply.Enabled = false;
            return;
        }

        if (targetDistance <= 0)
        {
            result.Text = "Result: record the UGREEN mouse first.";
            apply.Enabled = false;
            return;
        }

        if (!usable)
        {
            result.Text = "Result: UGREEN is about " + Math.Round(CountsToDpi(targetDistance)) + " DPI. Record the old mouse or apply the manual target DPI.";
            apply.Enabled = false;
            return;
        }

        double scale = CalculateScale();
        result.Text = "Result: old mouse about " + Math.Round(CountsToDpi(referenceDistance)) + " DPI, UGREEN about " + Math.Round(CountsToDpi(targetDistance)) + " DPI. Use " + Math.Round(scale * 100) + "% speed.";
        apply.Enabled = true;
    }

    private double CalculateScale()
    {
        if (targetDistance <= 0) return 1.0;
        return Math.Max(0.1, Math.Min(1.0, referenceDistance / targetDistance));
    }

    private double CalculateManualScale()
    {
        double targetDpi = (double)manualTargetDpi.Value;
        double measuredDpi = CountsToDpi(targetDistance);
        if (measuredDpi <= 0) return 1.0;
        return Math.Max(0.1, Math.Min(1.0, targetDpi / measuredDpi));
    }

    private double CountsToDpi(double counts)
    {
        double inches = (double)distanceCm.Value / 2.54;
        if (inches <= 0) return 0;
        return counts / inches;
    }

    private string SelectedTargetName()
    {
        CalibrationDeviceItem item = targetCombo.SelectedItem as CalibrationDeviceItem;
        return item == null ? "" : item.DeviceName;
    }

    private string SelectedReferenceName()
    {
        CalibrationDeviceItem item = referenceCombo.SelectedItem as CalibrationDeviceItem;
        return item == null ? "" : item.DeviceName;
    }

    private static void SelectComboItem(ComboBox combo, string deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName)) return;
        for (int i = 0; i < combo.Items.Count; i++)
        {
            CalibrationDeviceItem item = combo.Items[i] as CalibrationDeviceItem;
            if (item != null && string.Equals(item.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase))
            {
                combo.SelectedIndex = i;
                return;
            }
        }
    }

    private sealed class CalibrationDeviceItem
    {
        public readonly string DeviceName;
        private readonly int number;

        public CalibrationDeviceItem(string deviceName, int number)
        {
            DeviceName = deviceName;
            this.number = number;
        }

        public override string ToString()
        {
            return number + ". " + DeviceName;
        }
    }
}

internal sealed class LearnForm : Form
{
    private readonly Label title;
    private readonly Label body;
    private readonly Button ok;
    public event EventHandler CancelRequested;

    public LearnForm(double scale)
    {
        Text = "UGREEN Mouse Fix";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(480, 230);
        MinimumSize = new Size(440, 210);
        TopMost = true;
        ShowInTaskbar = true;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;

        title = new Label();
        title.Text = "Move only the UGREEN mouse";
        title.Font = new Font(SystemFonts.MessageBoxFont.FontFamily, 14, FontStyle.Bold);
        title.AutoSize = false;
        title.Location = new Point(18, 18);
        title.Size = new Size(420, 32);

        body = new Label();
        body.Text = "The first mouse that moves will be saved and slowed. Keep your old mouse still until this window confirms the selection.\r\n\r\nCurrent UGREEN speed target: " + Math.Round(scale * 100) + "%";
        body.AutoSize = false;
        body.Location = new Point(20, 62);
        body.Size = new Size(420, 76);

        ok = new Button();
        ok.Text = "Cancel";
        ok.Location = new Point(350, 148);
        ok.Size = new Size(86, 28);
        ok.Click += delegate
        {
            if (ok.Text == "Close")
            {
                Close();
            }
            else
            {
                if (CancelRequested != null) CancelRequested(this, EventArgs.Empty);
                Close();
            }
        };

        Controls.Add(title);
        Controls.Add(body);
        Controls.Add(ok);
    }

    public void ShowSaved()
    {
        if (InvokeRequired)
        {
            BeginInvoke(new Action(ShowSaved));
            return;
        }

        title.Text = "Mouse saved";
        body.Text = "Try both mice now. The selected mouse should feel slower, and the old mouse should feel unchanged.";
        ok.Text = "Close";
        Activate();
    }
}

internal sealed class Config
{
    public string DeviceName = "";
    public string MatchDeviceName = "";
    public double Scale = 0.45;

    public static Config Load(string path)
    {
        Config c = new Config();
        if (!File.Exists(path)) return c;

        string text = File.ReadAllText(path);
        Match device = Regex.Match(text, "\"DeviceName\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
        Match matchDevice = Regex.Match(text, "\"MatchDeviceName\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
        Match scale = Regex.Match(text, "\"Scale\"\\s*:\\s*([0-9.]+)");
        if (device.Success) c.DeviceName = Regex.Unescape(device.Groups[1].Value);
        if (matchDevice.Success) c.MatchDeviceName = Regex.Unescape(matchDevice.Groups[1].Value);
        if (scale.Success)
        {
            double parsed;
            if (double.TryParse(scale.Groups[1].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out parsed))
            {
                c.Scale = Math.Max(0.1, Math.Min(1.0, parsed));
            }
        }
        return c;
    }

    public void Save(string path)
    {
        string dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
        string text = "{\r\n  \"DeviceName\": \"" + Escape(DeviceName) + "\",\r\n  \"MatchDeviceName\": \"" + Escape(MatchDeviceName) + "\",\r\n  \"Scale\": " + Scale.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\r\n}\r\n";
        File.WriteAllText(path, text);
    }

    private static string Escape(string value)
    {
        return (value ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"");
    }
}

internal sealed class RawInputWindow : NativeWindow, IDisposable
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
        rid[0].hwndTarget = Handle;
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
                    if (!string.IsNullOrWhiteSpace(name)) result.Add(name);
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

internal static class NativeMethods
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





