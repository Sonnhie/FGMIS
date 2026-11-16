using System;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace FGScanner.UI
{
    internal static class ViewerPresentation
    {
        private const int WmSetRedraw = 0x000B;

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(
            IntPtr windowHandle,
            int message,
            IntPtr parameter,
            IntPtr result);

        public static void EnableDoubleBuffering(Control root)
        {
            if (root == null)
            {
                return;
            }

            PropertyInfo doubleBuffered = typeof(Control).GetProperty(
                "DoubleBuffered",
                BindingFlags.Instance | BindingFlags.NonPublic);

            EnableDoubleBuffering(root, doubleBuffered);
        }

        private static void EnableDoubleBuffering(Control control, PropertyInfo doubleBuffered)
        {
            doubleBuffered?.SetValue(control, true);
            foreach (Control child in control.Controls)
            {
                EnableDoubleBuffering(child, doubleBuffered);
            }
        }

        public static void PerformAtomicLayout(Control control, Action layoutAction)
        {
            if (control == null)
            {
                layoutAction?.Invoke();
                return;
            }

            bool redrawSuspended = control.IsHandleCreated;
            control.SuspendLayout();
            if (redrawSuspended)
            {
                SendMessage(control.Handle, WmSetRedraw, IntPtr.Zero, IntPtr.Zero);
            }

            try
            {
                layoutAction?.Invoke();
            }
            finally
            {
                control.ResumeLayout(true);
                if (redrawSuspended && !control.IsDisposed)
                {
                    SendMessage(control.Handle, WmSetRedraw, new IntPtr(1), IntPtr.Zero);
                    control.Invalidate(true);
                    control.Update();
                }
            }
        }

        public static Label ConfigureCollapsibleDetails(
            UserControl owner,
            Panel header,
            Panel details,
            Label title,
            Label searchLabel,
            TextBox searchBox,
            Action onClose)
        {
            details.Visible = false;
            details.BackColor = Color.White;
            header.Name = "RackHeader";
            header.Height = 52;

            var closeButton = new Button
            {
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                BackColor = Color.FromArgb(220, 53, 69),
                Cursor = Cursors.Hand,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = Color.White,
                Location = new Point(details.ClientSize.Width - 39, 8),
                Name = "CloseDetailsButton",
                Size = new Size(30, 28),
                TabStop = false,
                Text = "×",
                UseVisualStyleBackColor = false
            };
            closeButton.FlatAppearance.BorderSize = 0;
            closeButton.Click += (_, _) =>
            {
                PerformAtomicLayout(owner, () =>
                {
                    details.Visible = false;
                    onClose?.Invoke();
                    owner.PerformLayout();
                });
            };
            details.Controls.Add(closeButton);
            closeButton.BringToFront();

            var searchHost = new Panel
            {
                Dock = DockStyle.Fill,
                Name = "RackSearchPanel",
                Width = 430,
                BackColor = Color.White
            };

            searchLabel.Parent = searchHost;
            searchLabel.AutoSize = true;
            searchLabel.Location = new Point(8, 13);
            searchLabel.Text = "Find part number:";
            searchLabel.ForeColor = Color.FromArgb(23, 32, 51);
            searchLabel.Font = new Font("Segoe UI", 9F);
            searchBox.Parent = searchHost;
            searchBox.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            searchBox.Location = new Point(132, 10);
            searchBox.Size = new Size(170, 23);

            var searchStatus = new Label
            {
                AutoEllipsis = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 102, 184),
                Location = new Point(310, 12),
                Name = "RackSearchStatusLabel",
                Size = new Size(112, 20),
                Text = ""
            };
            var searchLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1,
                Padding = new Padding(8, 4, 8, 4)
            };
            searchLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            searchLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            searchLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
            searchLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            searchLabel.Anchor = AnchorStyles.Left;
            searchLabel.Margin = new Padding(0, 0, 8, 0);
            searchBox.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            searchBox.Margin = new Padding(0, 0, 8, 0);
            searchStatus.Dock = DockStyle.Fill;
            searchStatus.TextAlign = ContentAlignment.MiddleLeft;
            searchStatus.Margin = Padding.Empty;
            searchLayout.Controls.Add(searchLabel, 0, 0);
            searchLayout.Controls.Add(searchBox, 1, 0);
            searchLayout.Controls.Add(searchStatus, 2, 0);
            searchHost.Controls.Add(searchLayout);
            title.Dock = DockStyle.Fill;
            title.AutoSize = false;
            title.AutoEllipsis = true;
            title.Margin = Padding.Empty;
            title.Location = Point.Empty;
            title.TextAlign = ContentAlignment.MiddleCenter;
            var headerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1,
                Margin = Padding.Empty, Padding = Padding.Empty
            };
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 430));
            headerLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            searchHost.Margin = Padding.Empty;
            headerLayout.Controls.Add(title, 0, 0);
            headerLayout.Controls.Add(searchHost, 1, 0);
            header.Controls.Add(headerLayout);

            ArrangeDetails(details, closeButton);

            void ResizeDetails()
            {
                int preferredWidth = Math.Clamp((int)(owner.ClientSize.Width * 0.34), 420, 620);
                details.Width = Math.Min(preferredWidth, Math.Max(320, owner.ClientSize.Width - 320));
                headerLayout.ColumnStyles[1].Width = owner.ClientSize.Width < 900 ? 380 : 430;
            }

            owner.SizeChanged += (_, _) => ResizeDetails();
            ResizeDetails();
            return searchStatus;
        }

        private static void ArrangeDetails(Panel details, Button closeButton)
        {
            Control Find(string name) => details.Controls.Find(name, true)[0];
            var rack = Find("LblRack");
            var locations = Find("ListGrid");
            var items = Find("RackDataGridView");
            var boxes = Find("total_box_lbl");
            var quantity = Find("total_sum");
            var preview = Find("button2");
            foreach (Control child in details.Controls) child.Visible = false;
            var layout = new TableLayoutPanel
            {
                Name = "RackDetailsLayout", Dock = DockStyle.Fill,
                Padding = new Padding(16), ColumnCount = 1, RowCount = 7
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var style in new[]
            {
                new RowStyle(SizeType.Absolute, 40), new RowStyle(SizeType.Absolute, 28),
                new RowStyle(SizeType.Percent, 35), new RowStyle(SizeType.Absolute, 28),
                new RowStyle(SizeType.Percent, 65), new RowStyle(SizeType.AutoSize), new RowStyle(SizeType.AutoSize)
            }) layout.RowStyles.Add(style);
            var heading = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            heading.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
            heading.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            heading.Controls.Add(rack, 0, 0);
            heading.Controls.Add(closeButton, 1, 0);
            rack.Font = new Font("Segoe UI Semibold", 12F, FontStyle.Bold);
            rack.Dock = DockStyle.Fill;
            ((Label)rack).AutoSize = false;
            ((Label)rack).AutoEllipsis = true;
            ((Label)rack).TextAlign = ContentAlignment.MiddleLeft;
            closeButton.Anchor = AnchorStyles.Right;
            closeButton.Size = new Size(32, 32);
            layout.Controls.Add(heading, 0, 0);
            layout.Controls.Add(new Label { Text = "Part locations", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 1);
            layout.Controls.Add(locations, 0, 2);
            layout.Controls.Add(new Label { Text = "Rack items", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft }, 0, 3);
            layout.Controls.Add(items, 0, 4);
            var totals = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 1, RowCount = 2 };
            totals.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            totals.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            totals.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            totals.Controls.Add(boxes, 0, 0);
            totals.Controls.Add(quantity, 0, 1);
            foreach (var value in new[] { boxes, quantity })
            {
                var label = (Label)value;
                label.AutoSize = true;
                label.Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold);
                label.Margin = new Padding(0, 4, 0, 4);
            }
            layout.Controls.Add(totals, 0, 5);
            layout.Controls.Add(preview, 0, 6);
            preview.Dock = DockStyle.Fill;
            preview.Margin = new Padding(0, 8, 0, 0);
            foreach (var grid in new[] { locations, items })
            {
                grid.Dock = DockStyle.Fill;
                grid.Margin = Padding.Empty;
            }
            foreach (var control in new[] { rack, closeButton, locations, items, boxes, quantity, preview })
                control.Visible = true;
            details.Controls.Add(layout);
            layout.BringToFront();
        }

        public static void ConfigureRackLegend(
            Panel legend,
            params Control[] legacyLegendControls)
        {
            foreach (Control legacyControl in legacyLegendControls)
            {
                legacyControl.Visible = false;
            }

            if (legend.Controls.ContainsKey("RackLegendItems"))
            {
                return;
            }

            legend.Name = "RackLegendBar";
            legend.Dock = DockStyle.Top;
            legend.Height = 50;
            legend.BackColor = Color.White;
            legend.Padding = new Padding(14, 9, 14, 8);

            legend.Paint += (_, eventArgs) =>
            {
                using Pen border = new(Color.FromArgb(216, 225, 236));
                eventArgs.Graphics.DrawLine(
                    border,
                    0,
                    legend.ClientSize.Height - 1,
                    legend.ClientSize.Width,
                    legend.ClientSize.Height - 1);
            };

            var content = new FlowLayoutPanel
            {
                Name = "RackLegendItems",
                Dock = DockStyle.Fill,
                AutoScroll = false,
                BackColor = Color.White,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                WrapContents = true
            };

            content.Controls.Add(new Label
            {
                AutoSize = false,
                Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                ForeColor = Color.FromArgb(23, 32, 51),
                Margin = new Padding(0, 0, 12, 0),
                Size = new Size(54, 28),
                Text = "Legend",
                TextAlign = ContentAlignment.MiddleLeft
            });

            content.Controls.Add(CreateLegendItem("Available", Color.White, Color.FromArgb(122, 136, 153), 1));
            content.Controls.Add(CreateLegendItem("YAZAKI", Color.MediumPurple, Color.FromArgb(122, 136, 153), 1));
            content.Controls.Add(CreateLegendItem("EPPI", Color.LightGreen, Color.FromArgb(122, 136, 153), 1));
            content.Controls.Add(CreateLegendItem("BIPH", Color.SkyBlue, Color.FromArgb(122, 136, 153), 1));
            content.Controls.Add(CreateLegendItem("Other customer", Color.Gold, Color.FromArgb(122, 136, 153), 1));
            content.Controls.Add(CreateLegendItem("Selected", Color.White, Color.FromArgb(255, 111, 0), 3));
            content.Controls.Add(CreateLegendItem("Search match", Color.White, Color.FromArgb(0, 120, 215), 3));

            legend.Controls.Add(content);
            // Dock the shared header and legend before the right-hand details pane,
            // keeping search and status labels across the full viewer width.
            legend.SendToBack();
            legend.Parent?.Controls["RackHeader"]?.SendToBack();
            foreach (Control item in content.Controls)
                item.Margin = new Padding(item.Margin.Left, item.Margin.Top, item.Margin.Right, 4);
            void FitLegend()
            {
                int available = Math.Max(1, legend.ClientSize.Width - legend.Padding.Horizontal);
                int rows = 1, used = 0, rowHeight = 0;
                foreach (Control item in content.Controls)
                {
                    int width = item.Width + item.Margin.Horizontal;
                    if (used > 0 && used + width > available) { rows++; used = 0; }
                    used += width;
                    rowHeight = Math.Max(rowHeight, item.Height + item.Margin.Vertical);
                }
                int height = rows * rowHeight + legend.Padding.Vertical;
                if (legend.Height != height) legend.Height = height;
            }
            legend.SizeChanged += (_, _) => FitLegend();
            FitLegend();
            EnableDoubleBuffering(legend);
            EnableDoubleBuffering(content);
        }

        private static Control CreateLegendItem(
            string text,
            Color fillColor,
            Color borderColor,
            int borderWidth)
        {
            using Font measureFont = new("Segoe UI", 9F);
            int textWidth = TextRenderer.MeasureText(
                text,
                measureFont,
                Size.Empty,
                TextFormatFlags.SingleLine | TextFormatFlags.NoPadding).Width;

            var item = new Panel
            {
                AccessibleName = $"{text} rack status",
                BackColor = Color.FromArgb(248, 250, 252),
                Margin = new Padding(0, 0, 8, 0),
                Size = new Size(textWidth + 54, 28)
            };
            item.Paint += (_, eventArgs) =>
            {
                using Pen border = new(Color.FromArgb(226, 232, 240));
                eventArgs.Graphics.DrawRectangle(border, 0, 0, item.Width - 1, item.Height - 1);
            };

            var swatch = new Panel
            {
                BackColor = fillColor,
                Location = new Point(8, 6),
                Size = new Size(16, 16)
            };
            swatch.Paint += (_, eventArgs) =>
            {
                using Pen border = new(borderColor, borderWidth);
                int inset = Math.Max(0, borderWidth / 2);
                eventArgs.Graphics.DrawRectangle(
                    border,
                    inset,
                    inset,
                    swatch.Width - borderWidth,
                    swatch.Height - borderWidth);
            };

            item.Controls.Add(new Label
            {
                AutoSize = false,
                BackColor = Color.Transparent,
                Font = new Font("Segoe UI", 9F),
                ForeColor = Color.FromArgb(51, 65, 85),
                Location = new Point(30, 4),
                Size = new Size(textWidth + 16, 20),
                Text = text,
                TextAlign = ContentAlignment.MiddleLeft
            });
            item.Controls.Add(swatch);
            return item;
        }

        public static void ShowDetails(Control owner, Panel details)
        {
            PerformAtomicLayout(owner, () =>
            {
                if (!details.Visible)
                {
                    details.Visible = true;
                }

                details.BringToFront();
                owner.PerformLayout();
            });
        }
    }
}
