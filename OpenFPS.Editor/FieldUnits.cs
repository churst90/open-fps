using OpenFPS.Common;
using OpenFPS.Schema;

namespace OpenFPS.Editor;

/// <summary>
/// A field's value in the player's units. The schema's FieldDescriptor says values in the unit a model
/// declares, which is always SI; this says "m" as feet and "m/s" as miles an hour under US, reads a typed
/// value back as SI, and leaves every other unit as declared. It sits in the editor, the top of the
/// packages, because Schema may reference no package and may not be in the wire hash.
/// </summary>
public static class FieldUnits
{
    private static bool IsLength(FieldDescriptor field) => field.Unit == "m";
    private static bool IsSpeed(FieldDescriptor field) => field.Unit == "m/s";

    /// <summary>Metres as a US player reads them: feet. Metric and every other unit unchanged.</summary>
    public static double DisplayLength(double metres, bool us) => us ? metres / UnitWords.MetresPerFoot : metres;

    /// <summary>Feet a US player typed as metres. Metric and every other unit unchanged.</summary>
    public static double StoredLength(double typed, bool us) => us ? typed * UnitWords.MetresPerFoot : typed;

    /// <summary>Metres a second as a US player reads them: miles an hour.</summary>
    public static double DisplaySpeed(double metresPerSecond, bool us)
        => us ? metresPerSecond / UnitWords.MetresPerSecondPerMileAnHour : metresPerSecond;

    /// <summary>Miles an hour a US player typed as metres a second.</summary>
    public static double StoredSpeed(double typed, bool us)
        => us ? typed * UnitWords.MetresPerSecondPerMileAnHour : typed;

    /// <summary>The unit a player reads for this field: its own, or feet for a length and miles an hour
    /// for a speed under US. The stored unit never changes.</summary>
    public static string DisplayUnit(this FieldDescriptor field, bool us)
        => us && IsLength(field) ? "ft" : us && IsSpeed(field) ? "mph" : field.Unit;

    /// <summary>A stored value as the number a player reads: metres as feet, metres a second as miles an
    /// hour, everything else as stored.</summary>
    public static double DisplayNumber(this FieldDescriptor field, double stored, bool us)
        => IsLength(field) ? DisplayLength(stored, us)
         : IsSpeed(field) ? DisplaySpeed(stored, us)
         : stored;

    private static double StoredNumber(FieldDescriptor field, double typed, bool us)
        => IsLength(field) ? StoredLength(typed, us)
         : IsSpeed(field) ? StoredSpeed(typed, us)
         : typed;

    /// <summary>"30 to 90 dB": the range as said, or in a US player's units for a length or a speed.</summary>
    public static string RangeTextIn(this FieldDescriptor field, bool us)
        => field.Type is FieldType.Number or FieldType.Integer && field.Min != double.MinValue && field.Max != double.MaxValue
            ? $"{FieldDescriptor.Format(field.DisplayNumber(field.Min, us))} to {FieldDescriptor.Format(field.DisplayNumber(field.Max, us))}{(field.Unit.Length > 0 ? " " + field.DisplayUnit(us) : "")}"
            : field.Type == FieldType.Choice ? string.Join(", ", field.Choices)
            : field.Type == FieldType.Bool ? "on or off" : "";

    /// <summary>A value as a US or Metric player reads it.</summary>
    public static string Say(this FieldDescriptor field, string value, bool us)
    {
        if (field.Type == FieldType.Bool) return value.Equals("true", StringComparison.OrdinalIgnoreCase) ? "on" : "off";
        if (field.Type is FieldType.Number or FieldType.Integer
            && double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d))
            // NaN is how a model says "worked out from the rest" (an engine's revolutions before firing).
            return double.IsNaN(d) ? "worked out from the rest"
                 : FieldDescriptor.Format(field.DisplayNumber(d, us)) + (field.Unit.Length > 0 ? " " + field.DisplayUnit(us) : "");
        return value.Length == 0 ? "nothing" : value;
    }

    /// <summary>A stored value as it goes in an editor's text box: the player's number, no unit, and the
    /// same exact figure as before for Metric and every other unit.</summary>
    public static string DisplayValue(this FieldDescriptor field, string? stored, bool us)
    {
        if (stored == null) return "";
        if (field.Type is not (FieldType.Number or FieldType.Integer)) return stored;
        if (!double.TryParse(stored, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) || !double.IsFinite(d)) return "";
        if (us && (IsLength(field) || IsSpeed(field))) return FieldDescriptor.Format(field.DisplayNumber(d, us));
        float f = (float)d;
        return f == d ? f.ToString(System.Globalization.CultureInfo.InvariantCulture) : d.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Reads what a player typed as a stored value. A US player types a length in feet and a
    /// speed in miles an hour; what is stored is always metres and metres a second.</summary>
    public static bool TryParse(this FieldDescriptor field, string typed, out string value, out string error, bool us)
    {
        value = "";
        error = "";
        string text = (typed ?? "").Trim();
        string cap = field.Label.Length == 0 ? field.Label : char.ToUpperInvariant(field.Label[0]) + field.Label[1..];
        string range = field.RangeTextIn(us);
        if (field.ReadOnly) { error = $"{cap} cannot be changed here."; return false; }
        switch (field.Type)
        {
            case FieldType.Number:
            case FieldType.Integer:
            {
                if (!double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) || !double.IsFinite(d))
                { error = $"{cap} needs a number{(range.Length > 0 ? ", " + range : "")}."; return false; }
                double stored = StoredNumber(field, d, us);
                if (field.Type == FieldType.Integer && Math.Abs(d - Math.Round(d)) > 1e-9)
                { error = $"{cap} needs a whole number{(range.Length > 0 ? ", " + range : "")}."; return false; }
                if (stored < field.Min - 1e-9 || stored > field.Max + 1e-9)
                { error = $"{cap} must be {range}; {FieldDescriptor.Format(d)} is outside it."; return false; }
                value = field.Type == FieldType.Integer ? ((long)Math.Round(stored)).ToString(System.Globalization.CultureInfo.InvariantCulture)
                                                       : stored.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                return true;
            }
            case FieldType.Bool:
                switch (text.ToLowerInvariant())
                {
                    case "on": case "yes": case "true": case "1": value = "true"; return true;
                    case "off": case "no": case "false": case "0": value = "false"; return true;
                }
                error = $"{cap} is on or off.";
                return false;
            case FieldType.Choice:
            {
                var exact = field.Choices.FirstOrDefault(c => c.Equals(text, StringComparison.OrdinalIgnoreCase));
                if (exact != null) { value = exact; return true; }
                var starts = field.Choices.Where(c => c.StartsWith(text, StringComparison.OrdinalIgnoreCase)).ToList();
                if (text.Length > 0 && starts.Count == 1) { value = starts[0]; return true; }
                error = $"{cap} is one of: {string.Join(", ", field.Choices)}.";
                return false;
            }
            default:
                if (text.Length == 0) { error = $"{cap} needs some words."; return false; }
                if (text.Length > FieldDescriptor.MaxTextLength) { error = $"{cap} is at most {FieldDescriptor.MaxTextLength} letters."; return false; }
                if (text.Any(char.IsControl)) { error = $"{cap} cannot hold control characters."; return false; }
                value = text;
                return true;
        }
    }
}
