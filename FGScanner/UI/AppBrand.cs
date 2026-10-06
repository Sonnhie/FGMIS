using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace FGScanner.UI
{
    internal static class AppBrand
    {
        public const string ShortName = "FGIMS";
        public const string FullName = "Finished Goods Inventory Management System";

        private const string LogoResourceName = "FGScanner.Assets.Brand.fgims-logo.png";
        private const string IconResourceName = "FGScanner.Assets.Brand.fgims-logo.ico";

        public static void Apply(Form form)
        {
            if (form == null || form.IsDisposed)
            {
                return;
            }

            // A form's current icon may come from shared WinForms/application
            // resources. We do not own that instance, so disposing it here can
            // break dialogs (notably PrintPreviewDialog) that reuse the icon.
            form.Icon = CreateIcon();
        }

        public static void SetLogo(PictureBox pictureBox, Color backgroundColor)
        {
            if (pictureBox == null || pictureBox.IsDisposed)
            {
                return;
            }

            // The designer image may also be resource-owned; only replace it.
            pictureBox.Image = CreateLogo();
            pictureBox.BackColor = backgroundColor;
            pictureBox.SizeMode = PictureBoxSizeMode.Zoom;
        }

        private static Image CreateLogo()
        {
            using Stream stream = OpenResource(LogoResourceName);
            using Image image = Image.FromStream(stream);
            return new Bitmap(image);
        }

        private static Icon CreateIcon()
        {
            using Stream stream = OpenResource(IconResourceName);
            using Icon icon = new(stream);
            return (Icon)icon.Clone();
        }

        private static Stream OpenResource(string resourceName)
        {
            return Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName)
                ?? throw new InvalidOperationException($"Embedded brand asset was not found: {resourceName}");
        }
    }
}
