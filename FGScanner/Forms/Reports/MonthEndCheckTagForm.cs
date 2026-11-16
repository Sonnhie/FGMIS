using FGScanner.DTOs;
using FGScanner.Models;
using FGScanner.Services;
using FGScanner.UI;
using FGScanner.Util;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace FGScanner.Forms.Reports
{
    public sealed class MonthEndCheckTagForm : Form
    {
        private readonly string _userId;
        private readonly InventoryDbContext _dbContext;
        private readonly MonthEndCheckTagService _tagService;
        private readonly CheckTagPrintService _printService = new();
        private readonly InventoryCheckTagExcelService _excelService = new();
        private readonly PrintDocument _printDocument = new();
        private readonly DateTimePicker _cutoffDate = new();
        private readonly ComboBox _warehouse = new();
        private readonly ComboBox _generationMode = new();
        private readonly TextBox _rackFilter = new();
        private readonly TextBox _rackEndFilter = new();
        private readonly TextBox _partNumberFilter = new();
        private readonly CheckBox _prefillSystemCount = new();
        private readonly Button _previewButton = new();
        private readonly Button _historyButton = new();
        private readonly Button _exportButton = new();
        private readonly Label _statusLabel = new();
        private List<InventoryCheckTagData> _tags = new();

        public MonthEndCheckTagForm(string userId)
        {
            _userId = userId ?? string.Empty;
            _dbContext = new InventoryDbContext();
            _tagService = new MonthEndCheckTagService(_dbContext);

            InitializeUi();
            EnterpriseTheme.Apply(this);

            _printDocument.BeginPrint += (_, _) => _printService.Reset();
            _printDocument.PrintPage += PrintDocument_PrintPage;
            _printDocument.DefaultPageSettings.PaperSize = new PaperSize("A4", 827, 1169);
            _printDocument.DefaultPageSettings.Margins = new Margins(45, 45, 40, 40);
        }

        private void InitializeUi()
        {
            Text = "Month-End Inventory Check Tags";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(640, 454);
            Font = new Font("Segoe UI", 9F);

            var title = new Label
            {
                AutoSize = false,
                Font = new Font("Segoe UI", 16F, FontStyle.Bold),
                Location = new Point(24, 18),
                Size = new Size(590, 34),
                Text = "Generate Month-End Inventory Check Tags"
            };

            var explanation = new Label
            {
                AutoSize = false,
                ForeColor = Color.DimGray,
                Location = new Point(26, 56),
                Size = new Size(585, 40),
                Text = "Read-only report. Six tag panels print per A4 sheet; long box lists continue on extra panels. Balances use transaction history through the cutoff date."
            };

            AddFieldLabel("Cutoff date", 28, 108);
            DateTime firstDayOfCurrentMonth = new(DateTime.Today.Year, DateTime.Today.Month, 1);
            _cutoffDate.Format = DateTimePickerFormat.Custom;
            _cutoffDate.CustomFormat = "MMMM dd, yyyy";
            _cutoffDate.Location = new Point(145, 104);
            _cutoffDate.Size = new Size(185, 27);
            _cutoffDate.Value = firstDayOfCurrentMonth.AddDays(-1);

            AddFieldLabel("Warehouse", 350, 108);
            _warehouse.DropDownStyle = ComboBoxStyle.DropDownList;
            _warehouse.Items.AddRange(new object[] { "WH1", "WH2" });
            _warehouse.Location = new Point(455, 104);
            _warehouse.Size = new Size(150, 28);
            _warehouse.SelectedIndex = 0;

            AddFieldLabel("Print scope", 28, 151);
            _generationMode.DropDownStyle = ComboBoxStyle.DropDownList;
            _generationMode.Items.AddRange(new object[]
            {
                "All racks",
                "Selected rack only",
                "Rack range"
            });
            _generationMode.Location = new Point(145, 147);
            _generationMode.Size = new Size(185, 28);
            _generationMode.SelectedIndexChanged += PrintScope_SelectedIndexChanged;
            _generationMode.SelectedIndex = 0;

            AddFieldLabel("Rack / from", 350, 151);
            _rackFilter.Location = new Point(455, 147);
            _rackFilter.Size = new Size(150, 27);
            _rackFilter.PlaceholderText = "Select a rack scope";
            _rackFilter.CharacterCasing = CharacterCasing.Upper;
            _rackFilter.Enabled = false;

            AddFieldLabel("Part number", 28, 194);
            _partNumberFilter.Location = new Point(145, 190);
            _partNumberFilter.Size = new Size(185, 27);
            _partNumberFilter.PlaceholderText = "Optional print filter";
            _partNumberFilter.CharacterCasing = CharacterCasing.Upper;

            AddFieldLabel("Rack to", 350, 194);
            _rackEndFilter.Location = new Point(455, 190);
            _rackEndFilter.Size = new Size(150, 27);
            _rackEndFilter.PlaceholderText = "Select Rack range";
            _rackEndFilter.CharacterCasing = CharacterCasing.Upper;
            _rackEndFilter.Enabled = false;

            _prefillSystemCount.AutoSize = true;
            _prefillSystemCount.Location = new Point(145, 238);
            _prefillSystemCount.Text = "Prefill system quantity and boxes";
            _prefillSystemCount.Checked = false;

            var blindCountNote = new Label
            {
                AutoSize = false,
                ForeColor = Color.FromArgb(150, 85, 0),
                Location = new Point(28, 272),
                Size = new Size(577, 42),
                Text = "Missing box quantities show Verify. Rack ranges include both endpoints and apply to Saved Batches. Leave prefill unchecked for blind counting."
            };

            _previewButton.Location = new Point(455, 332);
            _previewButton.Size = new Size(150, 38);
            _previewButton.Text = "Generate Preview";
            _previewButton.Tag = EnterpriseTheme.ButtonRole.Primary;
            _previewButton.UseVisualStyleBackColor = true;
            _previewButton.Click += PreviewButton_Click;

            _statusLabel.AutoEllipsis = false;
            _statusLabel.Location = new Point(28, 324);
            _statusLabel.Size = new Size(577, 56);
            _statusLabel.TextAlign = ContentAlignment.TopLeft;

            _historyButton.Location = new Point(28, 388);
            _historyButton.Size = new Size(130, 30);
            _historyButton.Text = "Saved Batches";
            _historyButton.UseVisualStyleBackColor = true;
            _historyButton.Click += HistoryButton_Click;

            _exportButton.Location = new Point(315, 388);
            _exportButton.Size = new Size(130, 30);
            _exportButton.Text = "Export Excel";
            _exportButton.UseVisualStyleBackColor = true;
            _exportButton.Enabled = false;
            _exportButton.Click += ExportButton_Click;

            var closeButton = new Button
            {
                DialogResult = DialogResult.Cancel,
                Location = new Point(455, 388),
                Size = new Size(150, 30),
                Text = "Close",
                UseVisualStyleBackColor = true
            };

            Controls.Add(title);
            Controls.Add(explanation);
            Controls.Add(_cutoffDate);
            Controls.Add(_warehouse);
            Controls.Add(_generationMode);
            Controls.Add(_rackFilter);
            Controls.Add(_rackEndFilter);
            Controls.Add(_partNumberFilter);
            Controls.Add(_prefillSystemCount);
            Controls.Add(blindCountNote);
            Controls.Add(_previewButton);
            Controls.Add(_statusLabel);
            Controls.Add(_historyButton);
            Controls.Add(_exportButton);
            Controls.Add(closeButton);
            var actions = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, AutoSize = true, WrapContents = true,
                Padding = new Padding(24, 8, 24, 16)
            };
            closeButton.Width = 100;
            foreach (var button in new[] { _historyButton, _exportButton, _previewButton, closeButton })
            {
                button.Height = 36;
                button.Margin = new Padding(0, 0, 8, 0);
                actions.Controls.Add(button);
            }
            Controls.Add(actions);
            actions.BringToFront();
            _rackFilter.TextChanged += PrintFilter_Changed;
            _rackEndFilter.TextChanged += PrintFilter_Changed;
            _partNumberFilter.TextChanged += PrintFilter_Changed;
            CancelButton = closeButton;
        }

        private void AddFieldLabel(string text, int x, int y)
        {
            Controls.Add(new Label
            {
                AutoSize = true,
                Font = new Font("Segoe UI", 9F, FontStyle.Bold),
                Location = new Point(x, y),
                Text = text
            });
        }

        private async void PreviewButton_Click(object sender, EventArgs e)
        {
            await GenerateAndPreviewAsync();
        }

        private void PrintScope_SelectedIndexChanged(object sender, EventArgs e)
        {
            bool hasRackScope = _generationMode.SelectedIndex > 0;
            bool range = _generationMode.SelectedIndex == 2;
            _rackFilter.Enabled = hasRackScope;
            _rackEndFilter.Enabled = range;
            _rackFilter.PlaceholderText = hasRackScope ? "e.g. R1-01 (required)" : "Select a rack scope";
            _rackEndFilter.PlaceholderText = range ? "e.g. R1-10 (required)" : "Select Rack range";
            if (!hasRackScope)
            {
                _rackFilter.Clear();
            }
            if (!range)
                _rackEndFilter.Clear();
            PrintFilter_Changed(sender, e);
        }

        private void PrintFilter_Changed(object sender, EventArgs e)
        {
            // Require a fresh preview after changing scope so Excel cannot export
            // tags left over from a different rack selection.
            _exportButton.Enabled = false;
        }

        private bool ValidatePrintScope()
        {
            if (_generationMode.SelectedIndex == 0)
                return true;

            if (string.IsNullOrWhiteSpace(_rackFilter.Text))
            {
                _statusLabel.ForeColor = Color.DarkOrange;
                _statusLabel.Text = "Enter the exact rack location or the first rack of the range.";
                _rackFilter.Focus();
                return false;
            }
            if (_generationMode.SelectedIndex == 2)
            {
                try
                {
                    RackLocationRange.Parse(_rackFilter.Text, _rackEndFilter.Text);
                }
                catch (ArgumentException ex)
                {
                    _statusLabel.ForeColor = Color.DarkOrange;
                    _statusLabel.Text = ex.Message;
                    _rackEndFilter.Focus();
                    return false;
                }
            }
            return true;
        }

        private async Task GenerateAndPreviewAsync()
        {
            _previewButton.Enabled = false;
            _exportButton.Enabled = false;
            _statusLabel.ForeColor = Color.DimGray;
            _statusLabel.Text = "Calculating month-end balances...";

            try
            {
                bool perRack = _generationMode.SelectedIndex > 0;
                if (!ValidatePrintScope())
                    return;

                DateOnly cutoff = DateOnly.FromDateTime(_cutoffDate.Value.Date);
                string rack = perRack ? _rackFilter.Text : string.Empty;
                string rackEnd = _generationMode.SelectedIndex == 2 ? _rackEndFilter.Text : null;
                InventoryCheckTagBatchData batch;
                var existing = await _tagService.FindLatestBatchAsync(
                    cutoff,
                    _warehouse.Text,
                    perRack,
                    rack,
                    rackEndLocation: rackEnd);

                if (existing != null)
                {
                    DialogResult choice = MessageBox.Show(
                        this,
                        $"A finalized batch already exists for this scope.\n\n" +
                        $"Batch: {existing.BatchCode}\n" +
                        $"Revision: {existing.Revision}\n" +
                        $"Generated: {existing.CreatedAt:g} by {existing.CreatedBy}\n\n" +
                        "Yes = reprint the saved snapshot\n" +
                        "No = capture current stock as a new revision\n" +
                        "Cancel = do nothing",
                        "Existing Check-Tag Batch",
                        MessageBoxButtons.YesNoCancel,
                        MessageBoxIcon.Question);

                    if (choice == DialogResult.Cancel)
                    {
                        _statusLabel.Text = "Generation cancelled.";
                        return;
                    }

                    batch = choice == DialogResult.Yes
                        ? await _tagService.LoadBatchAsync(existing.BatchId)
                        : await _tagService.CreateSnapshotAsync(
                            cutoff,
                            _warehouse.Text,
                            perRack,
                            rack,
                            _prefillSystemCount.Checked,
                            _userId,
                            rackEndLocation: rackEnd);
                }
                else
                {
                    batch = await _tagService.CreateSnapshotAsync(
                        cutoff,
                        _warehouse.Text,
                        perRack,
                        rack,
                        _prefillSystemCount.Checked,
                        _userId,
                        rackEndLocation: rackEnd);
                }

                PreviewBatch(batch);
            }
            catch (Exception ex)
            {
                _statusLabel.ForeColor = Color.Firebrick;
                _statusLabel.Text = "Generation failed.";
                MessageBox.Show(
                    this,
                    $"Unable to generate check tags.\n\n{ex.Message}",
                    "Check Tag Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                _previewButton.Enabled = true;
            }
        }

        private async void HistoryButton_Click(object sender, EventArgs e)
        {
            _historyButton.Enabled = false;
            _exportButton.Enabled = false;
            try
            {
                if (!ValidatePrintScope())
                    return;

                using var history = new MonthEndCheckTagHistoryForm(_tagService);
                if (history.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                InventoryCheckTagBatchData batch =
                    await _tagService.LoadBatchAsync(history.SelectedBatchId);
                PreviewBatch(batch);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    $"Unable to open the saved batch.\n\n{ex.Message}",
                    "Batch History",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
            finally
            {
                _historyButton.Enabled = true;
            }
        }

        private async void ExportButton_Click(object sender, EventArgs e)
        {
            if (_tags.Count == 0)
            {
                MessageBox.Show(
                    this,
                    "Generate or load a saved check-tag batch before exporting.",
                    "Excel Export",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            string batchCode = _tags[0].BatchCode;
            string safeBatchCode = string.Concat(
                batchCode.Select(character =>
                    Path.GetInvalidFileNameChars().Contains(character) ? '_' : character));
            if (string.IsNullOrWhiteSpace(safeBatchCode))
            {
                safeBatchCode = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            }

            using var save = new SaveFileDialog
            {
                Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                Title = "Export Inventory Count Tags",
                DefaultExt = "xlsx",
                AddExtension = true,
                FileName = $"InventoryCheckTags_{safeBatchCode}.xlsx"
            };

            if (save.ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            _exportButton.Enabled = false;
            _statusLabel.ForeColor = Color.DimGray;
            _statusLabel.Text = "Exporting inventory count tags to Excel...";
            try
            {
                var result = await _excelService.ExportAsync(_tags, save.FileName);
                _statusLabel.ForeColor = result.isSuccess
                    ? Color.FromArgb(0, 110, 70)
                    : Color.Firebrick;
                _statusLabel.Text = result.Message;
                MessageBox.Show(
                    this,
                    result.Message,
                    result.isSuccess ? "Excel Export Complete" : "Excel Export Failed",
                    MessageBoxButtons.OK,
                    result.isSuccess ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
            finally
            {
                _exportButton.Enabled = _tags.Count > 0;
            }
        }

        private List<InventoryCheckTagData> ApplyPrintFilters(
            IEnumerable<InventoryCheckTagData> tags)
        {
            string rack = _rackFilter.Text.Trim();
            var range = _generationMode.SelectedIndex == 2
                ? RackLocationRange.Parse(rack, _rackEndFilter.Text)
                : null;
            string partNumber = _partNumberFilter.Text.Trim();
            return tags
                .Where(tag => range != null ? range.Contains(tag.RackLocation) :
                              _generationMode.SelectedIndex != 1 ||
                              string.Equals(tag.RackLocation?.Trim(), rack, StringComparison.OrdinalIgnoreCase))
                .Where(tag => string.IsNullOrWhiteSpace(partNumber) ||
                              tag.PartNumber.Contains(partNumber, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        private void PreviewBatch(InventoryCheckTagBatchData batch)
        {
            _tags = ApplyPrintFilters(batch.Tags);
            _exportButton.Enabled = _tags.Count > 0;
            if (_tags.Count == 0)
            {
                _statusLabel.ForeColor = Color.DarkOrange;
                _statusLabel.Text = "No saved tags match the selected rack and part-number filters.";
                return;
            }

            _statusLabel.ForeColor = Color.FromArgb(0, 110, 70);
            _statusLabel.Text =
                $"Batch {batch.BatchCode}: showing {_tags.Count:N0} of {batch.Tags.Count:N0} saved tags.";
            ShowPrintPreview();
        }

        private void ShowPrintPreview()
        {
            using var preview = new PrintPreviewDialog
            {
                Document = _printDocument,
                Width = 1100,
                Height = 850,
                StartPosition = FormStartPosition.CenterParent
            };
            preview.PrintPreviewControl.Zoom = 0.75;
            preview.ShowDialog(this);
        }

        private void PrintDocument_PrintPage(object sender, PrintPageEventArgs e)
        {
            _printService.PrintPage(_tags, e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _printDocument.Dispose();
                _dbContext.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
