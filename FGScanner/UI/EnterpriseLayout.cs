using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace FGScanner.UI
{
    /// <summary>
    /// Arranges the existing module controls without replacing their event handlers,
    /// bindings or selection behavior. All dimensions are 96-DPI design dimensions.
    /// </summary>
    internal static class EnterpriseLayout
    {
        private static readonly ConditionalWeakTable<Control, object> Arranged = new();
        private static readonly Font BodyFont = new("Segoe UI", 9F);
        private static readonly Font ValueFont = new("Segoe UI Semibold", 9F, FontStyle.Bold);

        public static void Apply(Control root)
        {
            if (root is not Form && root is not UserControl || Arranged.TryGetValue(root, out _)) return;
            Arranged.Add(root, new object());
            var context = new LayoutContext(root);
            switch (root.GetType().Name)
            {
                case "MainForm":
                case "Viewer": context.ArrangeShell(); break;
                case "Form1":
                    var host = (Form)root;
                    host.FormBorderStyle = FormBorderStyle.Sizable;
                    host.StartPosition = FormStartPosition.CenterParent;
                    ConfigureWindow(host, new Size(1100, 720), new Size(940, 600));
                    break;
                case "BPPS":
                case "Incoming": context.ArrangeIncoming(); break;
                case "ChangeLocations": context.ArrangeTransfer(); break;
                case "WarehouseReturn": context.ArrangeWarehouseReturn(); break;
                case "Shipments": context.ArrangeShipments(); break;
                case "InventoryControl": context.ArrangeInventory(); break;
                case "MasterList": context.ArrangeList(false); break;
                case "SlowMovingControl": context.ArrangeList(true); break;
                case "Ledger": context.ArrangeLedger(); break;
                case "ShipmentReport": context.ArrangeShipmentReport(); break;
                case "ReturnListControl": context.ArrangeReturnReport(); break;
                case "Dashboard": context.ArrangeDashboard(); break;
                case "ProductMasterlist": context.ArrangeProduct(); break;
                case "StockEdit": context.ArrangeDeduction(); break;
                case "login": context.ArrangeSignIn(); break;
            }
        }

        private static void ConfigureWindow(Form form, Size preferred, Size minimum)
        {
            form.ClientSize = preferred;
            form.MinimumSize = minimum;
            form.Shown += (_, _) =>
            {
                // A small/high-DPI workstation must still be able to reach all
                // controls through the module's scrollable layout.
                Rectangle work = Screen.FromControl(form).WorkingArea;
                form.MinimumSize = new Size(Math.Min(form.MinimumSize.Width, work.Width),
                    Math.Min(form.MinimumSize.Height, work.Height));
                form.Size = new Size(Math.Min(form.Width, work.Width), Math.Min(form.Height, work.Height));
                if (!work.Contains(form.Bounds))
                    form.Location = new Point(work.Left + (work.Width - form.Width) / 2,
                        work.Top + (work.Height - form.Height) / 2);
            };
        }

        private static TableLayoutPanel Table(int columns, params RowStyle[] rows)
        {
            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows.Length,
                Margin = Padding.Empty, Padding = Padding.Empty, GrowStyle = TableLayoutPanelGrowStyle.FixedSize
            };
            foreach (RowStyle row in rows) table.RowStyles.Add(row);
            return table;
        }

        private static RowStyle AutoRow() => new(SizeType.AutoSize);
        private static RowStyle FillRow(float percent = 100) => new(SizeType.Percent, percent);
        private static RowStyle FixedRow(float height) => new(SizeType.Absolute, height);

        private static Label Caption(string text) => new()
        {
            Text = text, AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft, Font = BodyFont,
            ForeColor = Color.FromArgb(23, 32, 51), Margin = new Padding(0, 0, 8, 0), Height = 28
        };

        private static void Cell(TableLayoutPanel table, Control control, int column, int row, int span = 1)
        {
            control.Visible = true;
            control.Dock = DockStyle.None;
            control.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            control.Margin = new Padding(0, 4, 8, 4);
            control.TabIndex = row * table.ColumnCount + column;
            if (control is Label label)
            {
                label.AutoSize = false;
                label.AutoEllipsis = true;
                label.Height = 24;
                label.TextAlign = ContentAlignment.MiddleLeft;
                label.Font = ValueFont;
            }
            table.Controls.Add(control, column, row);
            if (span > 1) table.SetColumnSpan(control, span);
        }

        private static FlowLayoutPanel Actions(params Control[] controls)
        {
            var flow = new FlowLayoutPanel
            {
                AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Dock = DockStyle.Fill, Margin = Padding.Empty, WrapContents = false,
                Padding = new Padding(0, 4, 0, 4)
            };
            foreach (Control control in controls)
            {
                control.Visible = true;
                control.Dock = DockStyle.None;
                control.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                control.Margin = new Padding(0, control is Button ? 0 : Math.Max(0, (36 - control.Height) / 2), 8, 0);
                if (control is Button) control.Height = 36;
                if (control is Label label)
                {
                    label.AutoSize = true;
                    label.Font = ValueFont;
                    label.Margin = new Padding(0, 10, 16, 0);
                }
                flow.Controls.Add(control);
            }
            return flow;
        }

        private sealed class LayoutContext
        {
            private readonly Control _root;
            private readonly Dictionary<string, Control> _controls;

            public LayoutContext(Control root)
            {
                _root = root;
                _controls = Descendants(root).Where(control => !string.IsNullOrEmpty(control.Name))
                    .GroupBy(control => control.Name).ToDictionary(group => group.Key, group => group.First());
            }

            private static IEnumerable<Control> Descendants(Control root)
            {
                foreach (Control child in root.Controls)
                {
                    yield return child;
                    foreach (Control descendant in Descendants(child)) yield return descendant;
                }
            }

            private Control C(string name) => _controls[name];
            private GroupBox Group(string name) => (GroupBox)C(name);

            private void Mount(TableLayoutPanel layout, Size? minimum = null)
            {
                foreach (Control old in _root.Controls.Cast<Control>().ToArray())
                    if (old is not StatusStrip) old.Visible = false;
                layout.Name = "EnterpriseModuleLayout";
                layout.Padding = new Padding(24, 16, 24, 16);
                layout.MinimumSize = minimum ?? new Size(900, 540);
                _root.Controls.Add(layout);
                layout.BringToFront();
                var scrollable = (ScrollableControl)_root;
                scrollable.AutoScroll = true;
                scrollable.AutoScrollMinSize = layout.MinimumSize;
            }

            private TableLayoutPanel PrepareGroup(GroupBox group, int columns)
            {
                foreach (Control old in group.Controls.Cast<Control>().ToArray()) old.Visible = false;
                group.Padding = new Padding(12, 12, 12, 12);
                var table = Table(columns);
                table.AutoSize = true;
                table.AutoSizeMode = AutoSizeMode.GrowAndShrink;
                table.Dock = DockStyle.Top;
                table.GrowStyle = TableLayoutPanelGrowStyle.AddRows;
                group.Controls.Add(table);
                table.BringToFront();
                return table;
            }

            private void Fields(string groupName, (string caption, string input, string action)[] fields,
                params string[] actions)
            {
                var table = PrepareGroup(Group(groupName), 3);
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                table.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                table.RowCount = fields.Length + (actions.Length > 0 ? 1 : 0);
                for (int row = 0; row < fields.Length; row++)
                {
                    table.RowStyles.Add(FixedRow(C(fields[row].input) is RichTextBox ? 72 : 40));
                    table.Controls.Add(Caption(fields[row].caption), 0, row);
                    Cell(table, C(fields[row].input), 1, row, fields[row].action == null ? 2 : 1);
                    if (fields[row].action != null) Cell(table, C(fields[row].action), 2, row);
                }
                if (actions.Length > 0)
                {
                    table.RowStyles.Add(AutoRow());
                    var footer = Actions(actions.Select(C).ToArray());
                    table.Controls.Add(footer, 0, fields.Length);
                    table.SetColumnSpan(footer, 3);
                }
            }

            private void Summary(string groupName, params (string caption, string value)[] fields)
            {
                var table = PrepareGroup(Group(groupName), 2);
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 120));
                table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                table.RowCount = fields.Length;
                for (int row = 0; row < fields.Length; row++)
                {
                    table.RowStyles.Add(AutoRow());
                    table.Controls.Add(Caption(fields[row].caption), 0, row);
                    Cell(table, C(fields[row].value), 1, row);
                }
            }

            private Control Pair(Control left, Control right)
            {
                var pair = Table(2, FillRow());
                pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 52));
                pair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 48));
                pair.Controls.Add(left, 0, 0);
                pair.Controls.Add(right, 1, 0);
                left.Dock = right.Dock = DockStyle.Fill;
                left.Visible = right.Visible = true;
                left.Margin = new Padding(0, 0, 8, 0);
                right.Margin = new Padding(8, 0, 0, 0);
                return pair;
            }

            private void GridBody(Control top, int topHeight, string gridName, Control footer = null)
            {
                var grid = C(gridName);
                var layout = footer == null ? Table(1, FixedRow(topHeight), FillRow())
                    : Table(1, FixedRow(topHeight), FillRow(), AutoRow());
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                if (top != null) layout.Controls.Add(top, 0, 0);
                grid.Visible = true;
                grid.Dock = DockStyle.Fill;
                grid.Margin = new Padding(0, 16, 0, 8);
                layout.Controls.Add(grid, 0, 1);
                if (footer != null) layout.Controls.Add(footer, 0, 2);
                Mount(layout);
            }

            public void ArrangeIncoming()
            {
                Fields("groupBox1", new[] { ("Warehouse", "WarehouseComboBox", (string)null),
                    ("File", "FileTextbox", "SelectFileButton") }, "UploadItemButton", "ClearButton");
                Summary("groupBox2", ("Part numbers", "PartcountLabel"), ("Customer", "CustomerLabel"),
                    ("Boxes", "BoxLabel"), ("Quantity", "QuantityLabel"));
                GridBody(Pair(C("groupBox1"), C("groupBox2")), 200, "RackTable");
            }

            public void ArrangeTransfer()
            {
                Fields("groupBox1", new[] { ("Warehouse", "WarehouseComboBox", (string)null),
                    ("Current rack", "currLocationComboBox", (string)null),
                    ("Destination rack", "newLocationComboBox", (string)null) }, "TransferButton");
                Summary("groupBox2", ("Part numbers", "PartcountLabel"), ("Customer", "CustomerLabel"),
                    ("Boxes", "BoxLabel"), ("Quantity", "QuantityLabel"));
                GridBody(Pair(C("groupBox1"), C("groupBox2")), 232, "RackTable");
            }

            public void ArrangeWarehouseReturn()
            {
                C("RemarkTextbox").Height = 56;
                Fields("groupBox1", new[] { ("Warehouse", "WarehouseComboBox", (string)null),
                    ("File", "FileTextbox", "SelectFileButton"), ("Destination", "LocationComboBox", (string)null),
                    ("Remarks", "RemarkTextbox", (string)null) }, "UploadItemButton", "GenerateReturnSlipBtn", "ClearButton");
                Summary("groupBox3", ("Part numbers", "PartcountLabel"), ("Boxes", "BoxLabel"),
                    ("Quantity", "QuantityLabel"), ("Return ID", "ReturnIdLabel"));
                GridBody(Pair(C("groupBox1"), C("groupBox3")), 296, "ReturnTable");
            }

            public void ArrangeShell()
            {
                var header = (Panel)C("panel2");
                header.Height = 52;
                var bar = Table(8, FillRow());
                bar.Padding = new Padding(16, 4, 8, 4);
                foreach (float width in new[] { 100F, 60F }) bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
                bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                foreach (float width in new[] { 60F, 104F, 60F, 80F }) bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
                bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                string user = _root.GetType().Name == "MainForm" ? "LblUser" : "label5";
                string[] names = { "label1", "label2", user, "label3", "DateLbl", "label4", "TimeLbl" };
                for (int column = 0; column < names.Length; column++)
                {
                    Cell(bar, C(names[column]), column, 0);
                    C(names[column]).Dock = DockStyle.Fill;
                }
                C("label1").Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold);
                string[] icons = _root.GetType().Name == "MainForm"
                    ? new[] { "minimize", "closebutton" } : new[] { "minimizedBtn", "MaxBtn", "CloseBtn" };
                var windowActions = Actions(icons.Select(C).ToArray());
                windowActions.WrapContents = false;
                windowActions.Anchor = AnchorStyles.Right;
                bar.Controls.Add(windowActions, 7, 0);
                header.Controls.Add(bar);
                ConfigureWindow((Form)_root, new Size(1100, 720), new Size(900, 600));
            }

            private Control Filters(int columns, params (string caption, string input)[] fields)
            {
                int rows = (fields.Length + columns - 1) / columns;
                var table = Table(columns, Enumerable.Range(0, rows).Select(_ => FixedRow(60)).ToArray());
                for (int column = 0; column < columns; column++)
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / columns));
                for (int index = 0; index < fields.Length; index++)
                {
                    var field = Table(1, FixedRow(20), FillRow());
                    field.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                    field.Margin = new Padding(0, 0, 12, 4);
                    field.Controls.Add(Caption(fields[index].caption), 0, 0);
                    Cell(field, C(fields[index].input), 0, 1);
                    table.Controls.Add(field, index % columns, index / columns);
                }
                return table;
            }

            private Control Footer(string page, string[] totals, params string[] leftActions)
            {
                var footer = Table(3, AutoRow());
                footer.AutoSize = true;
                footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
                footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
                footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                footer.Controls.Add(Actions(new[] { C(page) }.Concat(leftActions.Select(C)).ToArray()), 0, 0);
                footer.Controls.Add(Actions(totals.Select(C).ToArray()), 1, 0);
                footer.Controls.Add(Actions(C("BtnPrev"), C("BtnNext")), 2, 0);
                return footer;
            }

            public void ArrangeInventory()
            {
                ((DateTimePicker)C("ProductionDateFrom")).CustomFormat = "MM/dd/yyyy";
                ((DateTimePicker)C("ProductionDateTo")).CustomFormat = "MM/dd/yyyy";
                var top = Table(1, FixedRow(120), AutoRow());
                top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                top.Controls.Add(Filters(5, ("Part number", "TxtPartnumber"), ("Customer", "TxtCustomer"),
                    ("Rack location", "TxtLocation"), ("Production version", "TxtProductionVersion"),
                    ("Warehouse", "WarehouseFilter"), ("PPS type", "PpsTypeFilter"),
                    ("Movement", "MovementFilter"), ("Production date from", "ProductionDateFrom"),
                    ("Production date to", "ProductionDateTo")), 0, 0);
                top.Controls.Add(Actions(C("SearchButton"), C("ClearFiltersButton"), C("BtnExport")), 0, 1);
                GridBody(top, 168, "LogsTable", Footer("LblPage", new[] { "total_box_lbl", "total_sum" }, "CheckTagsButton"));
            }

            public void ArrangeList(bool slow)
            {
                var top = Table(2, FillRow());
                top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                top.Controls.Add(Filters(1, ("Part number", "TxtPartnumber")), 0, 0);
                var actions = Actions(C(slow ? "SearchButton" : "button1"), C(slow ? "BtnExport" : "addbtn"));
                actions.Dock = DockStyle.None;
                actions.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
                top.Controls.Add(actions, 1, 0);
                GridBody(top, 64, "LogsTable", Footer("LblPage",
                    slow ? new[] { "total_box_lbl", "total_sum" } : Array.Empty<string>()));
            }

            public void ArrangeLedger()
            {
                var filters = PrepareGroup(Group("groupBox1"), 1);
                filters.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                filters.RowCount = 2;
                filters.RowStyles.Add(FixedRow(180));
                filters.RowStyles.Add(AutoRow());
                filters.Controls.Add(Filters(2, ("Part number", "PartnumberTextbox"),
                    ("Warehouse", "warehouseidcmb"), ("Inventory date from", "PostingDate1"),
                    ("Inventory date to", "PostingDate2"), ("Production version", "ProdVerComboButton"),
                    ("View", "LedgerViewComboBox")), 0, 0);
                filters.Controls.Add(Actions(C("SearchBtn")), 0, 1);
                Summary("groupBox2", ("Part number", "partnumberlbl"), ("Part name", "partnamelbl"),
                    ("Customer", "customerlbl"), ("Beginning stock", "endstocklbl"));
                GridBody(Pair(C("groupBox1"), C("groupBox2")), 272, "StockCardtable", Actions(C("BtnExport")));
            }

            private Control GridSection(string title, string gridName)
            {
                var section = Table(1, FixedRow(28), FillRow());
                section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                var label = Caption(title);
                label.Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold);
                section.Controls.Add(label, 0, 0);
                var grid = C(gridName);
                grid.Visible = true;
                grid.Dock = DockStyle.Fill;
                grid.Margin = Padding.Empty;
                section.Controls.Add(grid, 0, 1);
                return section;
            }

            public void ArrangeShipmentReport() => ArrangeDocuments(false);
            public void ArrangeReturnReport() => ArrangeDocuments(true);

            private void ArrangeDocuments(bool returns)
            {
                Fields("groupBox1", returns
                    ? new[] { ("Start date", "StartDate", (string)null), ("End date", "EndDate", (string)null),
                        ("Transfer to", "TransferTocomboBox", (string)null) }
                    : new[] { ("Start date", "StartDate", (string)null), ("End date", "EndDate", (string)null),
                        ("Shipment ID", "ShipmentID", (string)null) }, returns ? "SearchButton" : "FilterButton");
                if (returns)
                    Summary("groupBox2", ("Return ID", "ReturnIDLabel"), ("Transfer to", "TransferLabel"),
                        ("Return date", "ReturnDate"), ("Return time", "ReturnTimeLabel"),
                        ("Items", "ReturnItemLabel"), ("Quantity", "ReturnQuantityLabel"), ("Boxes", "returnBoxLabel"));
                else
                    Summary("groupBox2", ("Shipment ID", "ShipmentIDLabel"), ("Shipment date", "ShipmentDateLabel"),
                        ("Quantity", "TotalQuantityLabel"), ("Boxes", "TotalBoxLabel"));

                string cancelName = returns ? "CancelReturnButton" : "CancelShipmentButton";
                C(cancelName).Tag = EnterpriseTheme.ButtonRole.Danger;
                var layout = Table(1, FixedRow(returns ? 288 : 224), FillRow(), AutoRow());
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.Controls.Add(Pair(C("groupBox1"), C("groupBox2")), 0, 0);
                var tables = Pair(GridSection(returns ? "Return documents" : "Shipment documents", returns ? "ReturnTable" : "ShipmentTable"),
                    GridSection(returns ? "Return items" : "Shipment items", returns ? "ReturnItemTable" : "ShipmentItemTable"));
                tables.Margin = new Padding(0, 16, 0, 8);
                layout.Controls.Add(tables, 0, 1);
                layout.Controls.Add(returns ? Actions(C("GenerateSlipbutton"), C(cancelName))
                    : Actions(C("ExportExcel"), C("GenerateButton"), C(cancelName)), 0, 2);
                Mount(layout);
            }

            public void ArrangeShipments()
            {
                Fields("groupBox2", new[] { ("DPI file", "DPITextBox", "DPIFileButton") }, "DPIClearButton");
                Fields("groupBox1", new[] { ("Warehouse", "WarehouseComboBox", (string)null),
                    ("Market code", "MarketCode", (string)null), ("FG file", "FileTextbox", "SelectFileButton") },
                    "UploadItemButton", "GeneratePackingListBtn", "ClearButton");
                var summary = PrepareGroup(Group("groupBox3"), 3);
                summary.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
                summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
                summary.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
                summary.RowCount = 6;
                for (int row = 0; row < 6; row++) summary.RowStyles.Add(FixedRow(32));
                summary.Controls.Add(Caption("Metric"), 0, 0);
                summary.Controls.Add(Caption("DPI"), 1, 0);
                summary.Controls.Add(Caption("Finished goods"), 2, 0);
                string[] captions = { "Part numbers", "Boxes", "Quantity" };
                string[] dpi = { "DPIPartcountLabel", "DPITotalBoxLabel", "DPITotalQuantityLabel" };
                string[] fg = { "PartcountLabel", "BoxLabel", "QuantityLabel" };
                for (int row = 0; row < 3; row++)
                {
                    summary.Controls.Add(Caption(captions[row]), 0, row + 1);
                    Cell(summary, C(dpi[row]), 1, row + 1);
                    Cell(summary, C(fg[row]), 2, row + 1);
                }
                summary.Controls.Add(Caption("Customer"), 0, 4);
                Cell(summary, C("CustomerLabel"), 1, 4, 2);
                summary.Controls.Add(Caption("Shipment ID"), 0, 5);
                Cell(summary, C("ShipmentIdLabel"), 1, 5, 2);

                var workflow = Table(1, FixedRow(136), FixedRow(232), FixedRow(248));
                workflow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                workflow.Dock = DockStyle.Top;
                workflow.AutoSize = true;
                for (int row = 0; row < 3; row++)
                {
                    Control group = C(row == 0 ? "groupBox2" : row == 1 ? "groupBox1" : "groupBox3");
                    group.Visible = true;
                    group.Dock = DockStyle.Fill;
                    group.Margin = new Padding(0, 0, 0, 12);
                    workflow.Controls.Add(group, 0, row);
                }
                var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
                scroll.Controls.Add(workflow);
                var lists = Table(1, FillRow(45), FillRow(55));
                lists.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                lists.Controls.Add(GridSection("DPI list", "DPITable"), 0, 0);
                var fgList = GridSection("Finished goods list", "ShipmenTable");
                fgList.Margin = new Padding(0, 16, 0, 0);
                lists.Controls.Add(fgList, 0, 1);
                var layout = Table(1, FillRow());
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.Controls.Add(Pair(scroll, lists), 0, 0);
                Mount(layout);
            }

            public void ArrangeDashboard()
            {
                var top = Table(2, FillRow());
                top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                var title = Caption("Inventory overview");
                title.Font = new Font("Segoe UI Semibold", 16F, FontStyle.Bold);
                top.Controls.Add(title, 0, 0);
                top.Controls.Add(Actions(C("label13"), C("cmbYear")), 1, 0);
                var cards = Table(4, FillRow());
                string[][] names = {
                    new[] { "panel2", "label3", "monthstock_lbl", "increase_lbl" },
                    new[] { "panel3", "label6", "ship_lbl", "shipanalytic_lbl" },
                    new[] { "panel4", "label8", "return_lbl", "returnanalytic_lbl" },
                    new[] { "panel5", "label11", "slowitem_lbl", "label12" }
                };
                for (int column = 0; column < 4; column++)
                {
                    cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
                    var card = C(names[column][0]);
                    var content = Table(1, FixedRow(28), FillRow(), FixedRow(28));
                    content.Padding = new Padding(16, 8, 16, 8);
                    content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                    for (int row = 0; row < 3; row++)
                    {
                        var label = (Label)C(names[column][row + 1]);
                        label.Dock = DockStyle.Fill;
                        label.AutoSize = false;
                        label.AutoEllipsis = true;
                        label.TextAlign = ContentAlignment.MiddleLeft;
                        label.Margin = Padding.Empty;
                        content.Controls.Add(label, 0, row);
                    }
                    card.Controls.Add(content);
                    card.Dock = DockStyle.Fill;
                    card.Visible = true;
                    card.Margin = new Padding(0, 0, column == 3 ? 0 : 16, 0);
                    cards.Controls.Add(card, column, 0);
                }
                var charts = Pair(C("cartesianChart1"), C("pieChart1"));
                var layout = Table(1, FixedRow(44), FixedRow(136), FillRow(55), FixedRow(28), FillRow(45));
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                layout.Controls.Add(top, 0, 0);
                layout.Controls.Add(cards, 0, 1);
                charts.Margin = new Padding(0, 16, 0, 12);
                layout.Controls.Add(charts, 0, 2);
                var heading = C("label2");
                heading.Visible = true;
                heading.Margin = Padding.Empty;
                ((Label)heading).AutoSize = false;
                ((Label)heading).TextAlign = ContentAlignment.MiddleLeft;
                heading.Dock = DockStyle.Fill;
                layout.Controls.Add(heading, 0, 3);
                var grid = C("SlowmovingTable");
                grid.Visible = true;
                grid.Dock = DockStyle.Fill;
                grid.Margin = Padding.Empty;
                layout.Controls.Add(grid, 0, 4);
                Mount(layout, new Size(900, 580));
            }

            public void ArrangeProduct()
            {
                Fields("groupBox1", new[] { ("Part number", "partlbl", (string)null),
                    ("Part name", "partnamelbl", (string)null), ("Customer", "customercmb", (string)null),
                    ("Pieces per box", "ppslbl", (string)null) });
                var layout = Table(1, FixedRow(40), FixedRow(236), FillRow(), AutoRow());
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                var title = C("label5");
                title.Visible = true;
                title.Dock = DockStyle.Fill;
                layout.Controls.Add(title, 0, 0);
                var group = C("groupBox1");
                group.Visible = true;
                group.Dock = DockStyle.Fill;
                layout.Controls.Add(group, 0, 1);
                layout.Controls.Add(Actions(C("button1"), C("button2")), 0, 3);
                Mount(layout, new Size(600, 360));
                var form = (Form)_root;
                form.Text = "Add product";
                form.StartPosition = FormStartPosition.CenterParent;
                form.CancelButton = (IButtonControl)C("button2");
                ConfigureWindow(form, new Size(660, 420), new Size(620, 400));
            }

            public void ArrangeDeduction()
            {
                Summary("groupBox1", ("Part number", "partnumberlbl"), ("Customer", "customerlbl"),
                    ("Production date", "proddatelbl"), ("Version", "prodverlbl"),
                    ("Current stock", "stockslbl"), ("Rack", "locationlbl"), ("Boxes", "boxlbl"));
                var inputs = Table(2, FixedRow(40), FixedRow(40), FixedRow(40));
                inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
                inputs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                string[] labels = { "Quantity to deduct", "Boxes to deduct", "Reason" };
                string[] names = { "Qtytxt", "BoxTxt", "reason_txtbox" };
                for (int row = 0; row < 3; row++)
                {
                    inputs.Controls.Add(Caption(labels[row]), 0, row);
                    Cell(inputs, C(names[row]), 1, row);
                }
                var layout = Table(1, FixedRow(280), FixedRow(120), FillRow(), AutoRow());
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                var group = C("groupBox1");
                group.Visible = true;
                group.Dock = DockStyle.Fill;
                layout.Controls.Add(group, 0, 0);
                layout.Controls.Add(inputs, 0, 1);
                layout.Controls.Add(Actions(C("button1"), C("cancelbtn")), 0, 3);
                Mount(layout, new Size(600, 480));
                var form = (Form)_root;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.Text = "Deduct stock";
                form.MaximizeBox = false;
                form.CancelButton = (IButtonControl)C("cancelbtn");
                ConfigureWindow(form, new Size(680, 540), new Size(640, 520));
            }
            public void ArrangeSignIn()
            {
                C("TxtUserId").Top = 102;
                C("label2").Top = 78;
                C("TxtPassword").Top = 182;
                C("label3").Top = 158;
                C("BtnSignIn").Top = 234;
                C("version_lbl").Top = 288;
            }
        }
    }
}
