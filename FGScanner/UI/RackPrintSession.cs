using System;

namespace FGScanner.UI
{
    // One active preview owns its card snapshot until it closes. Every rack selection,
    // including selecting the same rack again, invalidates an outstanding load.
    public sealed class RackPrintSession
    {
        private long _selectionVersion;
        private long? _printSelectionVersion;

        public string SelectedLocation { get; private set; }
        public bool IsPrinting => _printSelectionVersion.HasValue;
        public bool IsSelectionCurrent => IsPrinting && _printSelectionVersion == _selectionVersion;

        public void SelectLocation(string location)
        {
            SelectedLocation = location;
            _selectionVersion++;
        }

        public bool TryBegin()
        {
            if (IsPrinting || string.IsNullOrWhiteSpace(SelectedLocation))
            {
                return false;
            }

            _printSelectionVersion = _selectionVersion;
            return true;
        }

        public void End()
        {
            _printSelectionVersion = null;
        }
    }
}
