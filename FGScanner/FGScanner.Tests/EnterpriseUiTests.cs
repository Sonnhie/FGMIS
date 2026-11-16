using System.ComponentModel;
using System.Drawing;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows.Forms;
using FGScanner.Forms.DataEntry;
using FGScanner.Forms.Master;
using FGScanner.Forms.Reports;
using FGScanner.Forms.Viewer;
using FGScanner.Models;
using FGScanner.Services;
using FGScanner.UI;
using Xunit;

namespace FGScanner.Tests;

public class EnterpriseUiTests
{
    [Fact]
    public void Theme_PreservesLabelHierarchyAndStatusColorsAndKeepsButtonTextReadable() => OnUiThread(() =>
    {
        using var root = new UserControl();
        var total = new Label { Text = "Total quantity", Font = new Font("Bahnschrift Condensed", 12, FontStyle.Bold) };
        var status = new Label { Text = "Slow items", Font = new Font("Segoe UI", 20, FontStyle.Bold), ForeColor = Color.Red };
        var action = new Button { Text = "Generate Packing List", Size = new Size(80, 26) };
        root.Controls.AddRange(new Control[] { total, status, action });
        EnterpriseTheme.Apply(root);

        Assert.Equal(12F, total.Font.Size);
        Assert.True(total.Font.Bold);
        Assert.Equal(Color.Red.ToArgb(), status.ForeColor.ToArgb());
        Assert.Equal(9F, action.Font.Size);
        Assert.True(action.Height >= 32);
        Assert.True(action.Width >= TextRenderer.MeasureText(action.Text, action.Font).Width);
        int enabledColor = action.BackColor.ToArgb();
        action.Enabled = false;
        Assert.NotEqual(enabledColor, action.BackColor.ToArgb());
        action.Enabled = true;
        Assert.Equal(enabledColor, action.BackColor.ToArgb());
    });

    [Fact]
    public void History_KeepsCompactNumericColumnsAndFitsAtDefaultSize() => OnUiThread(() =>
    {
        using var context = new InventoryDbContext();
        using var history = new MonthEndCheckTagHistoryForm(new MonthEndCheckTagService(context));
        var grid = Descendants(history).OfType<DataGridView>().Single();
        Assert.Equal(55, grid.Columns[nameof(DTOs.InventoryCheckTagBatchSummary.Revision)]?.MinimumWidth);
        Assert.True(grid.Columns.Cast<DataGridViewColumn>().Sum(column => column.MinimumWidth) <= grid.Width);
        Assert.True(history.MinimumSize.Width >= 900);
    });

    [Theory]
    [InlineData("BPPS")]
    [InlineData("Incoming")]
    [InlineData("ChangeLocations")]
    [InlineData("WarehouseReturn")]
    [InlineData("Shipments")]
    [InlineData("InventoryControl")]
    [InlineData("MasterList")]
    [InlineData("SlowMovingControl")]
    [InlineData("Ledger")]
    [InlineData("ShipmentReport")]
    [InlineData("ReturnListControl")]
    [InlineData("Dashboard")]
    [InlineData("ProductMasterlist")]
    [InlineData("StockEdit")]
    [InlineData("MonthEndCheckTagForm")]
    [InlineData("MonthEndCheckTagHistoryForm")]
    [InlineData("MainWarehouseViewer")]
    [InlineData("EcozoneMainViewer")]
    [InlineData("MainForm")]
    [InlineData("Viewer")]
    [InlineData("Form1")]
    [InlineData("login")]
    [InlineData("SplashScreen")]
    public void ActualForms_KeepVisibleActionsWithinLayoutAtNormalAndSmallSizes(string name) => OnUiThread(() =>
    {
        using Control root = CreateScreen(name);
        EnterpriseTheme.Apply(root);
        SuppressDataLoading(root);
        foreach (var rackViewer in new[] { root }.Concat(Descendants(root))
            .Where(control => control is MainWarehouseViewer or EcozoneMainViewer).ToArray())
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var racks = rackViewer.GetType().GetField("Racks", flags)!.GetValue(rackViewer);
            rackViewer.GetType().GetMethod("InitializeRackViews", flags)!.Invoke(rackViewer, new[] { racks });
        }
        using var host = root is Form ? null : new Form
        {
            ClientSize = new Size(1100, 640), StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000), ShowInTaskbar = false
        };
        Form window = root as Form ?? host!;
        if (host != null)
        {
            root.Dock = DockStyle.Fill;
            host.Controls.Add(root);
        }
        window.StartPosition = FormStartPosition.Manual;
        window.Location = new Point(-32000, -32000);
        window.ShowInTaskbar = false;
        window.Show();
        Application.DoEvents();
        if (root is MainWarehouseViewer or EcozoneMainViewer)
        {
            // The production Load handler reveals this host after loading records.
            // These fixtures generate empty rack cells without running that handler.
            var rackHost = Descendants(root).OfType<FlowLayoutPanel>().Single(control => control.Name == "flowLayoutPanel1");
            rackHost.Visible = true;
        }
        foreach (Label label in Descendants(root).OfType<Label>())
        {
            if (label.Name == "DateLbl") label.Text = "11/16/2026";
            else if (label.Name == "TimeLbl") label.Text = "10:30:00";
            else if (label.Name == "LblRack") label.Text = "R1-01";
            else if (label.Text is "--" or "---" or "—")
                label.Text = label.Name.Contains("Customer") ? "Sample customer" : "1,234,567";
        }
        Application.DoEvents();
        SavePreview(window, name);
        ValidateVisibleActions(root, name);

        if (root is UserControl && name != "Dashboard")
        {
            window.ClientSize = new Size(920, 600);
            Application.DoEvents();
            ValidateVisibleActions(root, name + " small");
        }
        if (name is "MainWarehouseViewer" or "EcozoneMainViewer")
        {
            var searchLabel = Descendants(root).OfType<Label>().Single(label => label.Text == "Find part number:");
            Assert.NotEqual(searchLabel.BackColor.ToArgb(), searchLabel.ForeColor.ToArgb());
            var details = (Panel)root.GetType().GetField("panel1", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(root)!;
            details.Visible = true;
            Application.DoEvents();
            SavePreview(window, name + "-details");
            ValidateVisibleActions(root, name + " details");
            var legend = Descendants(root).OfType<FlowLayoutPanel>().Single(control => control.Name == "RackLegendItems");
            Assert.All(legend.Controls.Cast<Control>(), item =>
                Assert.True(item.Bottom <= legend.ClientSize.Height, $"{name}: legend item {item.AccessibleName} is clipped"));
            var header = root.Controls["RackHeader"]!;
            Assert.Equal(root.ClientSize.Width, header.Width);
            Assert.Equal(root.ClientSize.Width, legend.Parent!.Width);
            var search = Descendants(header).Single(control => control.Name == "RackSearchPanel");
            var title = Descendants(header).OfType<Label>().Single(label => label.Text == "RACK VIEWER");
            Assert.True(title.Right <= search.Left, $"{name}: header title overlaps the search panel");
        }
        window.Close();
    });

    [Theory]
    [InlineData("InventoryControl", 1.25F)]
    [InlineData("InventoryControl", 1.5F)]
    [InlineData("WarehouseReturn", 1.25F)]
    [InlineData("WarehouseReturn", 1.5F)]
    [InlineData("MonthEndCheckTagForm", 1.25F)]
    [InlineData("MonthEndCheckTagForm", 1.5F)]
    public void ScaledLayouts_KeepActionsInsideTheirContainers(string name, float scale) => OnUiThread(() =>
    {
        using Control root = CreateScreen(name);
        EnterpriseTheme.Apply(root);
        SuppressDataLoading(root);
        using var host = root is Form ? null : new Form
        {
            ClientSize = new Size(1000, 640), StartPosition = FormStartPosition.Manual,
            Location = new Point(-32000, -32000), ShowInTaskbar = false
        };
        Form window = root as Form ?? host!;
        if (host != null) { root.Dock = DockStyle.Fill; host.Controls.Add(root); }
        window.StartPosition = FormStartPosition.Manual;
        window.Location = new Point(-32000, -32000);
        window.ShowInTaskbar = false;
        window.Show();
        window.Scale(new SizeF(scale, scale));
        Application.DoEvents();
        ValidateVisibleActions(root, name + " scaled " + scale);
        SavePreview(window, name + "-scale-" + ((int)(scale * 100)).ToString());
        window.Close();
    });

    private static Control CreateScreen(string name) => name switch
    {
        "BPPS" => new BPPS("UI sample"),
        "Incoming" => new Incoming("UI sample"),
        "ChangeLocations" => new ChangeLocations("UI sample"),
        "WarehouseReturn" => new WarehouseReturn("UI sample"),
        "Shipments" => new Shipments("UI sample"),
        "InventoryControl" => new InventoryControl("UI sample"),
        "MasterList" => new MasterList("UI sample"),
        "SlowMovingControl" => new SlowMovingControl(),
        "Ledger" => new Ledger(),
        "ShipmentReport" => new FGScanner.Forms.Reports.ShipmentReport("UI sample"),
        "ReturnListControl" => new ReturnListControl("UI sample"),
        "Dashboard" => new Dashboard(),
        "ProductMasterlist" => new ProductMasterlist(),
        "StockEdit" => new StockEdit(100, "SAMPLE-PART-001", "R1-01", "A", new DateOnly(2026, 11, 1), 2, 200, "Sample customer", "WH1", "UI sample"),
        "MonthEndCheckTagForm" => new MonthEndCheckTagForm("UI sample"),
        "MonthEndCheckTagHistoryForm" => new MonthEndCheckTagHistoryForm(new MonthEndCheckTagService(new InventoryDbContext())),
        "MainWarehouseViewer" => new MainWarehouseViewer("UI sample"),
        "EcozoneMainViewer" => new EcozoneMainViewer("UI sample"),
        "MainForm" => new MainForm("UI sample", 2),
        "Viewer" => new Viewer("Warehouse", "UI sample"),
        "Form1" => new Form1(new InventoryControl("UI sample")),
        "login" => new login(),
        "SplashScreen" => new SplashScreen(),
        _ => throw new ArgumentException(name)
    };

    private static void ValidateVisibleActions(Control root, string screen)
    {
        foreach (var button in Descendants(root).OfType<Button>().Where(button => button.Visible && button.Image == null))
        {
            Assert.True(button.Font.Size >= 9, $"{screen}: {button.Name} uses {button.Font.Size} pt");
            bool rackCell = Ancestors(button).Any(parent => parent.Name == "flowLayoutPanel1");
            Assert.True(button.Height >= (rackCell ? 24 : 32), $"{screen}: {button.Name} is only {button.Height} px tall");
            if (button.Parent is TableLayoutPanel or FlowLayoutPanel)
            {
                Assert.True(button.Left >= 0 && button.Right <= button.Parent.ClientSize.Width + 1,
                    $"{screen}: {button.Name} {button.Bounds} exceeds {button.Parent.Name} {button.Parent.ClientSize}");
                Assert.True(button.Top >= 0 && button.Bottom <= button.Parent.ClientSize.Height + 1,
                    $"{screen}: {button.Name} {button.Bounds} exceeds parent height {button.Parent.ClientSize}");
            }
        }
    }

    private static void SavePreview(Form window, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("FGIMS_UI_PREVIEW_DIRECTORY");
        if (string.IsNullOrWhiteSpace(directory)) return;
        Directory.CreateDirectory(directory);
        using var bitmap = new Bitmap(window.Width, window.Height);
        window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
        bitmap.Save(Path.Combine(directory, name + ".png"));
        File.WriteAllText(Path.Combine(directory, name + ".json"), System.Text.Json.JsonSerializer.Serialize(
            Descendants(window).Select(control => new
            {
                control.Name, Type = control.GetType().Name, control.Text, control.Visible,
                Bounds = control.Bounds.ToString(), Parent = control.Parent?.Name,
                ParentSize = control.Parent?.ClientSize.ToString(),
                Foreground = control.ForeColor.ToArgb(), Background = control.BackColor.ToArgb()
            }), new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control descendant in Descendants(child)) yield return descendant;
        }
    }

    private static IEnumerable<Control> Ancestors(Control control)
    {
        for (Control? parent = control.Parent; parent != null; parent = parent.Parent) yield return parent;
    }

    private static void SuppressDataLoading(Control root)
    {
        // These are isolated visual fixtures. Remove application Load/Shown handlers
        // before creating handles so rendering never connects to the inventory DB,
        // authenticates, starts background refresh, or generates real snapshots.
        var eventsProperty = typeof(Component).GetProperty("Events", BindingFlags.Instance | BindingFlags.NonPublic)!;
        int keysFound = 0;
        foreach (Control control in new[] { root }.Concat(Descendants(root)).Where(control => control is Form or UserControl))
        {
            var events = (EventHandlerList)eventsProperty.GetValue(control)!;
            foreach (var type in new[] { typeof(Form), typeof(UserControl) })
            foreach (var field in type.GetFields(BindingFlags.Static | BindingFlags.NonPublic))
            {
                if (field.FieldType != typeof(object) ||
                    (!field.Name.Contains("load", StringComparison.OrdinalIgnoreCase) &&
                     !field.Name.Contains("shown", StringComparison.OrdinalIgnoreCase))) continue;
                object? key = field.GetValue(null);
                keysFound++;
                if (key != null && events[key] is Delegate handler) events.RemoveHandler(key, handler);
            }
        }
        Assert.True(keysFound > 0, "Could not disable data-loading events; do not render these fixtures.");
    }

    private static void OnUiThread(Action action)
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try { Application.EnableVisualStyles(); action(); }
            catch (Exception exception) { error = exception; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(45)), "UI validation did not finish within 45 seconds.");
        if (error != null) ExceptionDispatchInfo.Capture(error).Throw();
    }
}
