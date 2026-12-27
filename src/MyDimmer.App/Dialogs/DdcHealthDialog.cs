using System.Text;
using MyDimmer.Core;

namespace MyDimmer.App.Dialogs;

public sealed class DdcHealthDialog : Form
{
    private sealed class DisplayItem
    {
        public DisplayRuntime Runtime { get; init; } = null!;
        public override string ToString() => Runtime.Label;
    }

    private readonly AppHost _host;
    private readonly ListBox _displayList = new();
    private readonly TextBox _details = new();
    private readonly Button _runCheckButton = new();
    private readonly Button _resetButton = new();
    private readonly Button _closeButton = new();
    private readonly Label _summaryLabel = new();
    private string? _initialDisplayId;

    public DdcHealthDialog(AppHost host, string theme, string? initialDisplayId = null)
    {
        _host = host;
        _initialDisplayId = initialDisplayId;
        Text = "DDC/CI health";
        Icon = UiTheme.CreateAppIcon();
        AutoScaleMode = AutoScaleMode.None;
        Font = new Font("Segoe UI", 9.5f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(720, 560);

        _summaryLabel.SetBounds(16, 12, 688, 36);
        _summaryLabel.Text = "Health is computed from read-only DDC/CI probes and recent read/write history. Statistics persist in %LOCALAPPDATA%\\MyDimmer\\DdcHealth.json.";

        _displayList.SetBounds(16, 56, 250, 430);
        _displayList.IntegralHeight = false;
        _displayList.SelectedIndexChanged += (_, _) => UpdateDetails();

        _details.SetBounds(280, 56, 424, 430);
        _details.Multiline = true;
        _details.ReadOnly = true;
        _details.ScrollBars = ScrollBars.Vertical;
        _details.WordWrap = true;

        _runCheckButton.Text = "Run health check";
        _runCheckButton.SetBounds(16, 502, 150, 36);
        _runCheckButton.Click += (_, _) => RunHealthChecks();
        _resetButton.Text = "Reset statistics";
        _resetButton.SetBounds(176, 502, 140, 36);
        _resetButton.Click += (_, _) => ResetSelectedStatistics();
        _closeButton.Text = "Close";
        _closeButton.SetBounds(554, 502, 150, 36);
        _closeButton.Click += (_, _) => Close();

        Controls.AddRange(new Control[] { _summaryLabel, _displayList, _details, _runCheckButton, _resetButton, _closeButton });
        UiTheme.Apply(this, theme);
        RefreshList(initialDisplayId);
    }

    private void RefreshList(string? selectId)
    {
        var active = _host.Displays.ActiveDisplays;
        _displayList.Items.Clear();
        int selectIndex = 0;
        for (int i = 0; i < active.Count; i++)
        {
            _displayList.Items.Add(new DisplayItem { Runtime = active[i] });
            if (selectId != null && string.Equals(active[i].Id, selectId, StringComparison.OrdinalIgnoreCase)) selectIndex = i;
        }
        if (_displayList.Items.Count > 0) _displayList.SelectedIndex = Math.Min(selectIndex, _displayList.Items.Count - 1);
        UpdateDetails();
    }

    private void RunHealthChecks()
    {
        Cursor = Cursors.WaitCursor;
        try
        {
            foreach (var runtime in _host.Displays.ActiveDisplays)
            {
                _host.Displays.RunHealthCheck(runtime);
            }
        }
        finally
        {
            Cursor = Cursors.Default;
        }
        string? selectedId = (_displayList.SelectedItem as DisplayItem)?.Runtime.Id;
        RefreshList(selectedId);
    }

    private void ResetSelectedStatistics()
    {
        if (_displayList.SelectedItem is not DisplayItem item) return;
        _host.Displays.ResetHealthStatistics(item.Runtime.Id);
        RefreshList(item.Runtime.Id);
    }

    private void UpdateDetails()
    {
        if (_displayList.SelectedItem is not DisplayItem item)
        {
            _details.Text = "No active display.";
            _resetButton.Enabled = false;
            return;
        }
        _resetButton.Enabled = true;
        var runtime = item.Runtime;
        var h = _host.Displays.GetHealth(runtime.Id);
        var sb = new StringBuilder();
        sb.AppendLine(runtime.Label);
        sb.AppendLine($"Display ID: {runtime.Id}");
        sb.AppendLine($"Adapter: {(string.IsNullOrWhiteSpace(runtime.Adapter) ? "(unknown)" : runtime.Adapter)}");
        sb.AppendLine();
        sb.AppendLine($"Health: {h.HealthGrade} ({h.HealthScore}/100)");
        sb.AppendLine(DdcHealthMath.Recommendation(h));
        sb.AppendLine();
        sb.AppendLine($"Hardware available: {(runtime.HardwareAvailable ? "yes" : "no")} ({runtime.HardwareKind})");
        sb.AppendLine($"Hardware detail: {runtime.HardwareDetail}");
        sb.AppendLine($"DDC write path: {h.DdcWritePath ?? "none"}");
        sb.AppendLine($"Hardware range: {runtime.HardwareMin}-{runtime.HardwareMax}, current {runtime.HardwareCurrent}, original {(runtime.OriginalHardwareValue >= 0 ? runtime.OriginalHardwareValue.ToString() : "n/a")}");
        sb.AppendLine($"Fallback active (DdcFailed): {(runtime.DdcFailed ? "yes" : "no")}, consecutive failures: {h.ConsecutiveFailures}");
        sb.AppendLine();
        sb.AppendLine($"Capabilities string: {(h.CapabilitiesAvailable == true ? $"available ({h.AdvertisedVcpCount} VCP codes advertised)" : h.CapabilitiesAvailable == false ? "monitor did not report" : "not queried")}");
        if (!string.IsNullOrWhiteSpace(h.CapabilitiesSummary)) sb.AppendLine($"  {h.CapabilitiesSummary}");
        sb.AppendLine();
        sb.AppendLine($"Read latency last / avg / max: {FormatMs(h.LastReadLatencyMs)} / {FormatMs(h.AverageReadLatencyMs)} / {FormatMs(h.MaxReadLatencyMs)}");
        sb.AppendLine($"Last health check: {FormatTime(h.LastCheckUtc)}, latency {FormatMs(h.LastHealthCheckLatencyMs)}, value {(h.LastHealthCheckValue.HasValue ? h.LastHealthCheckValue.Value + " / max " + h.LastHealthCheckMax : "n/a")}");
        sb.AppendLine($"Counters: reads ok {h.ReadSuccessCount}, failed {h.ReadFailureCount}; writes ok {h.WriteSuccessCount}, failed {h.WriteFailureCount}; timeouts {h.TimeoutCount}; known-good reads {h.KnownGoodCount}; checks run {h.ChecksRun}");
        sb.AppendLine($"Last probe: {FormatTime(h.LastProbeUtc)}");
        sb.AppendLine($"Last read: {FormatTime(h.LastReadUtc)}");
        sb.AppendLine($"Last write: {FormatTime(h.LastWriteUtc)}");
        if (!string.IsNullOrWhiteSpace(h.LastError))
        {
            sb.AppendLine($"Last error ({FormatTime(h.LastErrorUtc)}): {h.LastError}");
        }
        _details.Text = sb.ToString();
        _details.SelectionLength = 0;
    }

    private static string FormatMs(double? value) => value.HasValue ? value.Value.ToString("0.0") + " ms" : "n/a";

    private static string FormatTime(DateTime? utc) => utc.HasValue ? utc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") : "never";
}
