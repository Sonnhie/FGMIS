using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using System.Windows.Forms.DataVisualization.Charting;

namespace FGScanner.UI
{
    /// <summary>
    /// Applies a consistent, high-density visual language to existing WinForms controls.
    /// This class intentionally changes presentation only; it does not alter control events,
    /// data binding, validation, or application workflows.
    /// </summary>
    public static class EnterpriseTheme
    {
        private static readonly ConditionalWeakTable<Control, ThemeMarker> ThemedControls = new();

        private static readonly Font StandardFont = new("Segoe UI", 9F, FontStyle.Regular);
        private static readonly Font EmphasisFont = new("Segoe UI Semibold", 9F, FontStyle.Bold);
        private static readonly Font SectionFont = new("Segoe UI Semibold", 11F, FontStyle.Bold);

        private static readonly Color Canvas = Color.FromArgb(244, 247, 251);
        private static readonly Color Surface = Color.White;
        private static readonly Color Navigation = Color.FromArgb(15, 42, 74);
        private static readonly Color Primary = Color.FromArgb(22, 78, 122);
        private static readonly Color PrimaryHover = Color.FromArgb(18, 63, 99);
        private static readonly Color Secondary = Color.FromArgb(235, 241, 247);
        private static readonly Color SecondaryHover = Color.FromArgb(219, 229, 240);
        private static readonly Color Danger = Color.FromArgb(220, 38, 38);
        private static readonly Color DangerHover = Color.FromArgb(185, 28, 28);
        private static readonly Color TextPrimary = Color.FromArgb(23, 32, 51);
        private static readonly Color TextMuted = Color.FromArgb(102, 112, 133);
        private static readonly Color Border = Color.FromArgb(216, 225, 236);

        /// <summary>
        /// Styles a form or user control and any present or future child controls.
        /// It is safe to call this more than once for the same root.
        /// </summary>
        public static void Apply(Control root)
        {
            if (root == null || root.IsDisposed)
            {
                return;
            }

            if (root is Form form)
            {
                AppBrand.Apply(form);
                form.BackColor = Canvas;
                form.Font = StandardFont;
            }

            root.SuspendLayout();
            try
            {
                EnterpriseLayout.Apply(root);
                ApplyRecursive(root);
            }
            finally
            {
                root.ResumeLayout(false);
            }
        }

        private static void ApplyRecursive(Control control)
        {
            if (IsRackElement(control))
            {
                return;
            }

            ApplyControl(control);

            foreach (Control child in control.Controls)
            {
                ApplyRecursive(child);
            }
        }

        private static void ApplyControl(Control control)
        {
            if (IsRackElement(control))
            {
                return;
            }

            if (ThemedControls.TryGetValue(control, out _))
            {
                return;
            }

            ThemedControls.Add(control, new ThemeMarker());
            control.ControlAdded += ControlAdded;

            if (control is Form or UserControl)
            {
                control.BackColor = Canvas;
                control.Font = StandardFont;
            }

            if (control.Font.Name.Equals("Bahnschrift Condensed", StringComparison.OrdinalIgnoreCase))
            {
                Font original = control.Font;
                control.Font = control is Label
                    ? new Font(original.Bold || original.Size >= 13F ? "Segoe UI Semibold" : "Segoe UI",
                        original.Size, original.Style)
                    : StandardFont;
            }

            switch (control)
            {
                case Button button:
                    StyleButton(button);
                    break;
                case DataGridView grid:
                    StyleGrid(grid);
                    break;
                case TextBox textBox:
                    StyleTextBox(textBox);
                    break;
                case RichTextBox richTextBox:
                    richTextBox.Font = StandardFont;
                    richTextBox.BackColor = Surface;
                    richTextBox.ForeColor = TextPrimary;
                    richTextBox.BorderStyle = BorderStyle.FixedSingle;
                    break;
                case ComboBox comboBox:
                    StyleComboBox(comboBox);
                    break;
                case DateTimePicker dateTimePicker:
                    StyleDateTimePicker(dateTimePicker);
                    break;
                case NumericUpDown numericUpDown:
                    StyleNumericUpDown(numericUpDown);
                    break;
                case GroupBox groupBox:
                    StyleGroupBox(groupBox);
                    break;
                case FlowLayoutPanel flowPanel:
                    flowPanel.BackColor = control.Parent?.BackColor ?? Canvas;
                    break;
                case TableLayoutPanel tablePanel:
                    tablePanel.BackColor = control.Parent?.BackColor ?? Canvas;
                    break;
                case Panel panel:
                    StylePanel(panel);
                    break;
                case MenuStrip menuStrip:
                    StyleMenuStrip(menuStrip);
                    break;
                case StatusStrip statusStrip:
                    StyleStatusStrip(statusStrip);
                    break;
                case ToolStrip toolStrip:
                    StyleToolStrip(toolStrip);
                    break;
                case Chart chart:
                    StyleChart(chart);
                    break;
                case Label label:
                    StyleLabel(label);
                    break;
                case CheckBox checkBox:
                    StyleCheckBox(checkBox);
                    break;
                case RadioButton radioButton:
                    StyleRadioButton(radioButton);
                    break;
                case TabControl tabControl:
                    StyleTabControl(tabControl);
                    break;
                case PictureBox pictureBox:
                    StyleActionPictureBox(pictureBox);
                    break;
            }

            AddAccessibilityMetadata(control);
        }

        private static void ControlAdded(object sender, ControlEventArgs eventArgs)
        {
            if (eventArgs.Control != null && !IsRackElement(eventArgs.Control))
            {
                ApplyRecursive(eventArgs.Control);
            }
        }

        private static void StyleButton(Button button)
        {
            if (IsRackButton(button))
            {
                return;
            }

            // Keep dedicated icon-only window controls unchanged.
            if (button.Image != null)
            {
                return;
            }

            button.UseVisualStyleBackColor = false;
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 0;
            button.Font = EmphasisFont;
            button.Cursor = Cursors.Hand;
            button.Padding = button.Text.Length == 1 ? Padding.Empty : new Padding(10, 0, 10, 0);
            button.AutoEllipsis = false;
            button.AutoSize = true;
            button.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            SizeButton(button);
            button.TextChanged += (_, _) => SizeButton(button);
            button.Resize += (_, _) => ApplyRoundedRegion(button, 7);
            ApplyRoundedRegion(button, 7);
            button.EnabledChanged += (_, _) => UpdateButtonEnabledAppearance(button);

            string text = button.Text ?? string.Empty;
            string name = button.Name ?? string.Empty;
            string token = $"{text} {name}".ToUpperInvariant();

            if (button.Tag is ButtonRole.Danger || token.Contains("DELETE") || token.Contains("DEDUCT") || token.Contains("REMOVE"))
            {
                button.BackColor = Danger;
                button.ForeColor = Color.White;
                button.FlatAppearance.MouseOverBackColor = DangerHover;
                button.FlatAppearance.MouseDownBackColor = DangerHover;
                UpdateButtonEnabledAppearance(button);
                return;
            }

            if (button.Tag is ButtonRole.Secondary || (button.Tag is not ButtonRole.Primary &&
                (token.Contains("CLEAR") || token.Contains("PREV") || token.Contains("NEXT") ||
                 token.Contains("SELECT FILE") || token.Contains("CLOSE") || token.Contains("CANCEL"))))
            {
                button.BackColor = Secondary;
                button.ForeColor = Primary;
                button.FlatAppearance.BorderSize = 1;
                button.FlatAppearance.BorderColor = Border;
                button.FlatAppearance.MouseOverBackColor = SecondaryHover;
                button.FlatAppearance.MouseDownBackColor = SecondaryHover;
                UpdateButtonEnabledAppearance(button);
                return;
            }

            button.BackColor = Primary;
            button.ForeColor = Color.White;
            button.FlatAppearance.MouseOverBackColor = PrimaryHover;
            button.FlatAppearance.MouseDownBackColor = PrimaryHover;
            UpdateButtonEnabledAppearance(button);
        }

        private static void UpdateButtonEnabledAppearance(Button button)
        {
            if (!button.Enabled)
            {
                button.BackColor = Color.FromArgb(230, 235, 241);
                button.ForeColor = TextMuted;
                return;
            }
            string token = (button.Text + " " + button.Name).ToUpperInvariant();
            bool danger = button.Tag is ButtonRole.Danger || token.Contains("DELETE") ||
                token.Contains("DEDUCT") || token.Contains("REMOVE");
            bool secondary = button.FlatAppearance.BorderSize == 1;
            button.BackColor = danger ? Danger : secondary ? Secondary : Primary;
            button.ForeColor = secondary && !danger ? Primary : Color.White;
        }

        public enum ButtonRole { Primary, Secondary, Danger }

        private static void SizeButton(Button button)
        {
            if (string.IsNullOrWhiteSpace(button.Text) || button.Width <= 0)
            {
                return;
            }

            int minimumWidth = button.Text.Length == 1 ? 32 : 80;
            float scale = button.DeviceDpi / 96F;
            int textWidth = TextRenderer.MeasureText(button.Text, button.Font, Size.Empty,
                TextFormatFlags.SingleLine).Width + button.Padding.Horizontal + 8;
            button.MinimumSize = new Size(
                button.Name == "BtnSignIn" ? (int)(255 * scale) : Math.Max((int)(minimumWidth * scale), textWidth),
                (int)((button.Name == "BtnSignIn" ? 40 : 32) * scale));
        }

        private static void StyleTextBox(TextBox textBox)
        {
            textBox.Font = StandardFont;
            void UpdateState()
            {
                textBox.BackColor = !textBox.Enabled || textBox.ReadOnly ? Color.FromArgb(238, 242, 247) : Surface;
                textBox.ForeColor = textBox.Enabled ? TextPrimary : TextMuted;
            }
            UpdateState();
            textBox.EnabledChanged += (_, _) => UpdateState();
            textBox.ReadOnlyChanged += (_, _) => UpdateState();
            textBox.BorderStyle = BorderStyle.FixedSingle;
        }

        private static void StyleComboBox(ComboBox comboBox)
        {
            comboBox.Font = StandardFont;
            comboBox.BackColor = Surface;
            comboBox.ForeColor = TextPrimary;
            comboBox.FlatStyle = FlatStyle.Standard;
        }

        private static void StyleDateTimePicker(DateTimePicker dateTimePicker)
        {
            dateTimePicker.Font = StandardFont;
            dateTimePicker.CalendarForeColor = TextPrimary;
            dateTimePicker.CalendarMonthBackground = Surface;
            dateTimePicker.CalendarTitleBackColor = Primary;
            dateTimePicker.CalendarTitleForeColor = Color.White;
        }

        private static void StyleNumericUpDown(NumericUpDown numericUpDown)
        {
            numericUpDown.Font = StandardFont;
            numericUpDown.BackColor = Surface;
            numericUpDown.ForeColor = TextPrimary;
            numericUpDown.BorderStyle = BorderStyle.FixedSingle;
        }

        private static void StyleGrid(DataGridView grid)
        {
            grid.BackgroundColor = Surface;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.GridColor = Border;
            grid.EnableHeadersVisualStyles = false;
            grid.RowHeadersVisible = false;
            grid.ScrollBars = ScrollBars.Both;
            grid.AllowUserToResizeColumns = true;
            // Preserve each screen's existing selection behavior. Some reports use
            // multi-cell selection to calculate totals in their current event handlers.
            grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None;
            grid.RowTemplate.Height = Math.Max(grid.RowTemplate.Height, 34);
            grid.DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Surface,
                ForeColor = TextPrimary,
                SelectionBackColor = Color.FromArgb(224, 242, 254),
                SelectionForeColor = TextPrimary,
                Padding = new Padding(6, 0, 6, 0),
                Font = StandardFont
            };
            grid.AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Color.FromArgb(249, 250, 251),
                ForeColor = TextPrimary,
                SelectionBackColor = Color.FromArgb(224, 242, 254),
                SelectionForeColor = TextPrimary,
                Padding = new Padding(6, 0, 6, 0),
                Font = StandardFont
            };
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Navigation,
                ForeColor = Color.White,
                SelectionBackColor = Navigation,
                SelectionForeColor = Color.White,
                Alignment = DataGridViewContentAlignment.MiddleLeft,
                Font = EmphasisFont,
                Padding = new Padding(6, 0, 6, 0)
            };
            grid.ColumnHeadersHeight = Math.Max(grid.ColumnHeadersHeight, 38);

            // Ensure tables with many columns remain scrollable horizontally and readable
            grid.DataBindingComplete += (sender, e) =>
            {
                if (grid.IsHandleCreated)
                {
                    grid.BeginInvoke(new Action(() => ConfigureGridScrollability(grid)));
                }
                else
                {
                    ConfigureGridScrollability(grid);
                }
            };

            grid.ColumnAdded += (sender, e) =>
            {
                if (e.Column != null)
                {
                    e.Column.MinimumWidth = Math.Max(e.Column.MinimumWidth, GetColumnComfortableMinWidth(e.Column));
                }
            };

            grid.Resize += (sender, e) =>
            {
                if (grid.IsHandleCreated)
                {
                    grid.BeginInvoke(new Action(() => ConfigureGridScrollability(grid)));
                }
            };

            ConfigureGridScrollability(grid);
        }

        private static void ConfigureGridScrollability(DataGridView grid)
        {
            if (grid == null || grid.IsDisposed || grid.Columns.Count == 0)
            {
                return;
            }

            grid.ScrollBars = ScrollBars.Both;
            grid.AllowUserToResizeColumns = true;

            int totalComfortableWidth = 0;

            foreach (DataGridViewColumn col in grid.Columns)
            {
                if (!col.Visible) continue;

                int minColWidth = GetColumnComfortableMinWidth(col);
                col.MinimumWidth = Math.Max(col.MinimumWidth, minColWidth);
                totalComfortableWidth += col.MinimumWidth;
            }

            int availableWidth = grid.ClientSize.Width;

            // Keep flexible columns when their actual minima fit. Column count alone
            // does not justify forcing a table to scroll horizontally.
            if (totalComfortableWidth > availableWidth)
            {
                foreach (DataGridViewColumn col in grid.Columns)
                {
                    if (!col.Visible) continue;

                    if (col.AutoSizeMode == DataGridViewAutoSizeColumnMode.Fill)
                    {
                        col.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                        col.Width = Math.Max(col.Width, col.MinimumWidth);
                    }
                    else if (col.Width < col.MinimumWidth)
                    {
                        col.Width = col.MinimumWidth;
                    }
                }
            }
        }

        private static int GetColumnComfortableMinWidth(DataGridViewColumn col)
        {
            // An explicit screen-specific minimum takes precedence over heuristics.
            if (col.MinimumWidth > 5)
                return col.MinimumWidth;

            string name = (col.HeaderText ?? col.Name ?? string.Empty).ToUpperInvariant();

            if (name == "REVISION" || name == "TAGS") return 55;
            if (name == "WAREHOUSE") return 75;
            if (name == "CUTOFF") return 95;
            if (name == "SCOPE") return 180;

            if (name.Contains("DATE") || name.Contains("TIME"))
            {
                return 100;
            }
            if (name.Contains("CONTROL") || name.Contains("TRANSACTION") || name.Contains("SHIPMENT") || name.Contains("RETURN"))
            {
                return 145;
            }
            if (name.Contains("PART NUMBER") || name.Contains("PARTNUMBER") || name.Contains("PART NO"))
            {
                return 130;
            }
            if (name.Contains("PART NAME") || name.Contains("PARTNAME") || name.Contains("CUSTOMER"))
            {
                return 130;
            }
            if (name.Contains("CLASSIFICATION") || name.Contains("REMARKS") || name.Contains("STATUS") || name.Contains("LOCATION"))
            {
                return 125;
            }
            if (name.Contains("QUANTITY") || name.Contains("QTY") || name.Contains("BOX") || name.Contains("PPS") || name.Contains("STOCK"))
            {
                return 75;
            }
            if (name.Contains("VERSION") || name.Contains("VER"))
            {
                return 80;
            }
            if (col is DataGridViewButtonColumn)
            {
                return 90;
            }

            return Math.Clamp(TextRenderer.MeasureText(col.HeaderText, EmphasisFont).Width + 20, 64, 180);
        }

        private static void StylePanel(Panel panel)
        {
            if (IsNavigationHeader(panel))
            {
                panel.BackColor = Navigation;
                return;
            }

            if (!HasNeutralBackground(panel.BackColor))
            {
                return;
            }

            // Do not alter main docking/container panels
            if (panel.Dock == DockStyle.Fill || panel.Name == "panel1" || panel.Name == "panel2")
            {
                return;
            }

            panel.BackColor = Surface;
            panel.Paint += PaintSurfaceBorder;
        }

        private static bool IsNavigationHeader(Panel panel)
        {
            return panel != null &&
                   panel.Dock == DockStyle.Top &&
                    (panel.Name.Equals("panel2", StringComparison.OrdinalIgnoreCase) ||
                     panel.Name == "RackHeader" || panel.Name == "NavigationHeader");
        }

        private static void PaintSurfaceBorder(object sender, PaintEventArgs eventArgs)
        {
            if (sender is not Panel panel || panel.Width < 2 || panel.Height < 2)
            {
                return;
            }

            ControlPaint.DrawBorder(eventArgs.Graphics, panel.ClientRectangle, Border, ButtonBorderStyle.Solid);
        }

        private static void StyleMenuStrip(MenuStrip menuStrip)
        {
            menuStrip.BackColor = Surface;
            menuStrip.ForeColor = TextPrimary;
            menuStrip.Font = EmphasisFont;
            menuStrip.AutoSize = true;
            menuStrip.Padding = new Padding(14, 7, 14, 7);
            menuStrip.Renderer = new ToolStripProfessionalRenderer(new EnterpriseColorTable());
            StyleToolStripItems(menuStrip.Items);

            foreach (ToolStripItem item in menuStrip.Items)
            {
                item.Font = EmphasisFont;
                item.Padding = new Padding(10, 3, 10, 3);
            }
        }

        private static void StyleStatusStrip(StatusStrip statusStrip)
        {
            statusStrip.BackColor = Surface;
            statusStrip.ForeColor = TextMuted;
            statusStrip.Font = StandardFont;
            statusStrip.Padding = new Padding(8, 3, 8, 3);
            statusStrip.SizingGrip = false;
            statusStrip.Renderer = new ToolStripProfessionalRenderer(new EnterpriseColorTable());
            StyleToolStripItems(statusStrip.Items);
        }

        private static void StyleToolStrip(ToolStrip toolStrip)
        {
            toolStrip.BackColor = Surface;
            toolStrip.ForeColor = TextPrimary;
            toolStrip.Font = StandardFont;
            toolStrip.Padding = new Padding(8, 4, 8, 4);
            toolStrip.Renderer = new ToolStripProfessionalRenderer(new EnterpriseColorTable());
            StyleToolStripItems(toolStrip.Items);
        }

        private static void StyleToolStripItems(ToolStripItemCollection items)
        {
            foreach (ToolStripItem item in items)
            {
                item.ForeColor = TextPrimary;
                item.Font = StandardFont;
                item.Padding = new Padding(6, 3, 6, 3);

                if (item is ToolStripDropDownItem dropDownItem)
                {
                    dropDownItem.DropDown.BackColor = Surface;
                    dropDownItem.DropDown.ForeColor = TextPrimary;
                    dropDownItem.DropDown.Renderer = new ToolStripProfessionalRenderer(new EnterpriseColorTable());
                    StyleToolStripItems(dropDownItem.DropDownItems);
                }
            }
        }

        private static void StyleChart(Chart chart)
        {
            chart.BackColor = Surface;
            chart.BorderlineColor = Border;
            chart.BorderlineDashStyle = ChartDashStyle.Solid;

            foreach (ChartArea area in chart.ChartAreas)
            {
                area.BackColor = Surface;
                area.BorderColor = Border;
                area.AxisX.LineColor = Border;
                area.AxisY.LineColor = Border;
                area.AxisX.MajorGrid.LineColor = Color.FromArgb(235, 238, 242);
                area.AxisY.MajorGrid.LineColor = Color.FromArgb(235, 238, 242);
                area.AxisX.LabelStyle.ForeColor = TextMuted;
                area.AxisY.LabelStyle.ForeColor = TextMuted;
            }
        }

        private static void StyleLabel(Label label)
        {
            if (IsInsideNavigation(label))
            {
                label.ForeColor = Color.White;
                label.BackColor = Color.Transparent;
                return;
            }

            if (!HasNeutralBackground(label.BackColor))
            {
                return;
            }

            if (label.Font.Size >= 13F)
            {
                label.Font = new Font("Segoe UI Semibold", label.Font.Size, FontStyle.Bold);
                if (label.ForeColor.ToArgb() == Color.Black.ToArgb() ||
                    label.ForeColor.ToArgb() == SystemColors.ControlText.ToArgb())
                    label.ForeColor = Navigation;
                return;
            }

            if (label.ForeColor.ToArgb() == Color.Black.ToArgb() ||
                label.ForeColor.ToArgb() == SystemColors.ControlText.ToArgb())
            {
                label.ForeColor = TextPrimary;
            }
        }

        private static bool IsInsideNavigation(Control control)
        {
            for (Control parent = control.Parent; parent != null; parent = parent.Parent)
            {
                if (parent.Name == "RackSearchPanel") return false;
                if (parent is Panel panel && IsNavigationHeader(panel)) return true;
            }
            return false;
        }

        private static void StyleGroupBox(GroupBox groupBox)
        {
            groupBox.BackColor = Surface;
            groupBox.ForeColor = Navigation;
            groupBox.Font = SectionFont;
        }

        private static void StyleCheckBox(CheckBox checkBox)
        {
            checkBox.Font = StandardFont;
            checkBox.ForeColor = TextPrimary;
            checkBox.FlatStyle = FlatStyle.Flat;
            checkBox.Cursor = Cursors.Hand;
        }

        private static void StyleRadioButton(RadioButton radioButton)
        {
            radioButton.Font = StandardFont;
            radioButton.ForeColor = TextPrimary;
            radioButton.FlatStyle = FlatStyle.Flat;
            radioButton.Cursor = Cursors.Hand;
        }

        private static void StyleTabControl(TabControl tabControl)
        {
            tabControl.Font = EmphasisFont;
            tabControl.DrawMode = TabDrawMode.Normal;

            foreach (TabPage page in tabControl.TabPages)
            {
                page.BackColor = Canvas;
                page.ForeColor = TextPrimary;
            }
        }

        private static void ApplyRoundedRegion(Control control, int radius)
        {
            if (control.Width <= 0 || control.Height <= 0)
            {
                return;
            }

            int diameter = Math.Min(radius * 2, Math.Min(control.Width, control.Height));
            using GraphicsPath path = new();
            path.AddArc(0, 0, diameter, diameter, 180, 90);
            path.AddArc(control.Width - diameter, 0, diameter, diameter, 270, 90);
            path.AddArc(control.Width - diameter, control.Height - diameter, diameter, diameter, 0, 90);
            path.AddArc(0, control.Height - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();

            Region previousRegion = control.Region;
            control.Region = new Region(path);
            previousRegion?.Dispose();
        }

        private static void StyleActionPictureBox(PictureBox pictureBox)
        {
            string token = pictureBox.Name ?? string.Empty;
            if (!token.Contains("close", StringComparison.OrdinalIgnoreCase) &&
                !token.Contains("minimize", StringComparison.OrdinalIgnoreCase) &&
                !token.Contains("max", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            pictureBox.Cursor = Cursors.Hand;
            pictureBox.AccessibleRole = AccessibleRole.PushButton;
            pictureBox.AccessibleName = token.Contains("close", StringComparison.OrdinalIgnoreCase)
                ? "Close window"
                : token.Contains("minimize", StringComparison.OrdinalIgnoreCase)
                    ? "Minimize window"
                    : "Maximize or restore window";
        }

        private static void AddAccessibilityMetadata(Control control)
        {
            if (IsRackElement(control) || (control is Button b && IsRackButton(b)))
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(control.AccessibleName))
            {
                return;
            }

            if (control is Button button && !string.IsNullOrWhiteSpace(button.Text))
            {
                control.AccessibleName = button.Text;
            }
            else if (control is TextBox or ComboBox or DateTimePicker or NumericUpDown)
            {
                control.AccessibleName = ToWords(control.Name);
            }
            else if (control is DataGridView)
            {
                control.AccessibleName = ToWords(control.Name);
            }
        }

        private static string ToWords(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "Input";
            }

            return System.Text.RegularExpressions.Regex.Replace(value, "([a-z])([A-Z])", "$1 $2")
                .Replace("cmb", "", StringComparison.OrdinalIgnoreCase)
                .Replace("txt", "", StringComparison.OrdinalIgnoreCase)
                .Trim();
        }

        private static bool HasNeutralBackground(Color color)
        {
            return color.IsEmpty ||
                   color.ToArgb() == SystemColors.Control.ToArgb() ||
                   color.ToArgb() == SystemColors.ButtonFace.ToArgb() ||
                   color.ToArgb() == SystemColors.Window.ToArgb() ||
                   color.ToArgb() == Color.White.ToArgb() ||
                    color.ToArgb() == Canvas.ToArgb() ||
                   color.ToArgb() == Color.WhiteSmoke.ToArgb();
        }

        private static bool IsRackElement(Control control)
        {
            if (control == null)
            {
                return false;
            }

            if (control is FlowLayoutPanel flow && flow.Name == "flowLayoutPanel1")
            {
                return true;
            }

            Control current = control;
            while (current != null)
            {
                if (current is FlowLayoutPanel flowParent && flowParent.Name == "flowLayoutPanel1")
                {
                    return true;
                }

                if (current is Panel panel && panel.Tag is string tag && !string.IsNullOrEmpty(tag))
                {
                    return true;
                }

                current = current.Parent;
            }

            return false;
        }

        private static bool IsRackButton(Button button)
        {
            if (IsRackElement(button))
            {
                return true;
            }

            if (button.Parent is Panel p && p.Tag is string)
            {
                return true;
            }

            if (System.Text.RegularExpressions.Regex.IsMatch(button.Text ?? string.Empty, @"^[A-Z0-9-]+-\d{2}$"))
            {
                return true;
            }

            return false;
        }

        private sealed class ThemeMarker
        {
        }

        private sealed class EnterpriseColorTable : ProfessionalColorTable
        {
            public override Color MenuStripGradientBegin => Surface;
            public override Color MenuStripGradientEnd => Surface;
            public override Color ToolStripDropDownBackground => Surface;
            public override Color ImageMarginGradientBegin => Surface;
            public override Color ImageMarginGradientMiddle => Surface;
            public override Color ImageMarginGradientEnd => Surface;
            public override Color MenuItemSelected => Color.FromArgb(224, 242, 254);
            public override Color MenuItemSelectedGradientBegin => Color.FromArgb(224, 242, 254);
            public override Color MenuItemSelectedGradientEnd => Color.FromArgb(224, 242, 254);
            public override Color MenuItemBorder => Color.FromArgb(125, 211, 252);
            public override Color MenuItemPressedGradientBegin => Color.FromArgb(224, 242, 254);
            public override Color MenuItemPressedGradientMiddle => Color.FromArgb(224, 242, 254);
            public override Color MenuItemPressedGradientEnd => Color.FromArgb(224, 242, 254);
            public override Color ButtonSelectedHighlight => Color.FromArgb(224, 242, 254);
            public override Color ButtonSelectedHighlightBorder => Color.FromArgb(125, 211, 252);
            public override Color ToolStripBorder => Border;
            public override Color SeparatorDark => Border;
            public override Color SeparatorLight => Surface;
            public override Color StatusStripGradientBegin => Surface;
            public override Color StatusStripGradientEnd => Surface;
        }
    }
}
