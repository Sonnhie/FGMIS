using System;
using System.Globalization;

namespace FGScanner.Util
{
    public sealed class RackLocationRange
    {
        public string StartRack { get; }
        public string EndRack { get; }
        public string ScopeKey => $"{StartRack}..{EndRack}";

        private readonly string _prefix;
        private readonly int _first;
        private readonly int _last;
        private readonly int _digits;

        private RackLocationRange(string start, string end, string prefix, int first, int last, int digits)
        {
            StartRack = start;
            EndRack = end;
            _prefix = prefix;
            _first = first;
            _last = last;
            _digits = digits;
        }

        public static RackLocationRange Parse(string from, string to)
        {
            string start = (from ?? string.Empty).Trim().ToUpperInvariant();
            string end = (to ?? string.Empty).Trim().ToUpperInvariant();
            if (!TryReadRack(start, out string startPrefix, out string startSuffix, out int first) ||
                !TryReadRack(end, out string endPrefix, out string endSuffix, out int last) ||
                startPrefix != endPrefix)
            {
                throw new ArgumentException("Enter racks with the same prefix, e.g. R1-01 to R1-10.");
            }

            // Preserve the rack numbering format: 01..10 includes 01, 02, ... 10,
            // but does not accidentally include a separately named rack such as 010.
            int digits = Math.Max(PaddingWidth(startSuffix), PaddingWidth(endSuffix));
            if (Format(first, digits) != startSuffix || Format(last, digits) != endSuffix)
                throw new ArgumentException("Use the same rack number format, e.g. R1-01 to R1-10.");
            if (first > last)
                throw new ArgumentException("Rack from must be before or equal to Rack to.");
            if (start.Length + end.Length + 2 > 100)
                throw new ArgumentException("The combined rack range must be at most 100 characters.");

            return new RackLocationRange(start, end, startPrefix, first, last, digits);
        }

        public bool Contains(string rack)
        {
            string value = (rack ?? string.Empty).Trim().ToUpperInvariant();
            return TryReadRack(value, out string prefix, out string suffix, out int number) &&
                prefix == _prefix && number >= _first && number <= _last &&
                suffix == Format(number, _digits);
        }

        private static int PaddingWidth(string suffix) =>
            suffix.Length > 1 && suffix[0] == '0' ? suffix.Length : 1;

        private static string Format(int number, int digits) =>
            number.ToString($"D{digits}", CultureInfo.InvariantCulture);

        private static bool TryReadRack(string rack, out string prefix, out string suffix, out int number)
        {
            int separator = rack.LastIndexOf('-');
            prefix = separator > 0 ? rack.Substring(0, separator + 1) : string.Empty;
            suffix = separator > 0 ? rack.Substring(separator + 1) : string.Empty;
            return int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
                prefix.Length > 0;
        }
    }
}
