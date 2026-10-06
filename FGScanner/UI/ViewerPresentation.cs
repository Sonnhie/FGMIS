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
                Dock = DockStyle.Right,
                Name = "RackSearchPanel",
                Width = 430
            };

            searchLabel.Parent = searchHost;
            searchLabel.AutoSize = true;
            searchLabel.Location = new Point(8, 13);
            searchLabel.Text = "Find part number:";
            searchLabel.ForeColor = Color.White;
            searchBox.Parent = searchHost;
            searchBox.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            searchBox.Location = new Point(132, 10);
            searchBox.Size = new Size(170, 23);

            var searchStatus = new Label
            {
                AutoEllipsis = true,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = Color.FromArgb(0, 102, 184),
                Location = new Point(310, 12),
                Name = "RackSearchStatusLabel",
                Size = new Size(112, 20),
                Text = ""
            };
            searchHost.Controls.Add(searchStatus);
            header.Controls.Add(searchHost);
            searchHost.BringToFront();

            title.Dock = DockStyle.Fill;
            title.Location = Point.Empty;
            title.TextAlign = ContentAlignment.MiddleCenter;

            void ResizeDetails()
            {
                int preferredWidth = Math.Clamp((int)(owner.ClientSize.Width * 0.34), 420, 620);
                details.Width = Math.Min(preferredWidth, Math.Max(320, owner.ClientSize.Width - 320));
                searchHost.Width = owner.ClientSize.Width < 900 ? 380 : 430;
            }

            owner.SizeChanged += (_, _) => ResizeDetails();
            ResizeDetails();
            return searchStatus;
        }

        public static void ConfigureRackLegend(
            UserControl owner,
            Panel header,
            Panel legend,
            params Control[] legacyLegendControls)
        {
            foreach (Control legacyControl in legacyLegendControls)
            {
                legacyControl.Visible = false;
            }

            if (owner.Controls.ContainsKey("RackLegendBar"))
            {
                return;
            }

            var legendBar = new Panel
            {
                Name = "RackLegendBar",
                Dock = DockStyle.Top,
                Height = 50,
                BackColor = Color.White,
                Padding = new Padding(14, 9, 14, 8)
            };

            legend.Paint += (_, eventArgs) =>
            {
                using Pen border = new(Color.FromArgb(216, 225, 236));
                eventArgs.Graphics.DrawLine(
                    border,
                    0,
                    legendBar.ClientSize.Height - 1,
                    legendBar.ClientSize.Width,
                    legendBar.ClientSize.Height - 1);
            };

            var content = new FlowLayoutPanel
            {
                Name = "RackLegendItems",
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Color.White,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = Padding.Empty,
                Padding = Padding.Empty,
                WrapContents = false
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
            owner.Controls.Add(legendBar);

            // Keep the primary header at the top and the persistent legend directly below it.
            //legendBar.BringToFront();
            //header.BringToFront();
            EnableDoubleBuffering(legendBar);
            EnableDoubleBuffering(content);
        }

        private static Control CreateLegendItem(
            string text,
            Color fillColor,
            Color borderColor,
            int borderWidth)
        {
            using Font measureFont = new("Segoe UI", 8.5F);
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
                Size = new Size(textWidth + 42, 28)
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
                Font = new Font("Segoe UI", 8.5F),
                ForeColor = Color.FromArgb(51, 65, 85),
                Location = new Point(30, 4),
                Size = new Size(textWidth + 4, 20),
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
