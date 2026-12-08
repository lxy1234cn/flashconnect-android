using System.Globalization;

namespace FlashConnect.Services.Version;

/// <summary>
/// 语义版本，兼容现有客户端的 1.1 / 2.0 / 2.0.1 / 2.1 格式。
/// 缺省段补 0；只接受非负整数段。
/// </summary>
public readonly record struct SemanticVersion(
    int Major,
    int Minor,
    int Patch,
    int Revision) : IComparable<SemanticVersion>
{
    public static bool TryParse(string? text, out SemanticVersion version)
    {
        version = default;

        if (string.IsNullOrWhiteSpace(text))
            return false;

        var value = text.Trim();

        // 允许 v2.0 这类前缀，但版本接口当前不带 v
        if (value.StartsWith('v') || value.StartsWith('V'))
            value = value[1..];

        var parts = value.Split('.');
        if (parts.Length is < 2 or > 4)
            return false;

        var numbers = new int[4];

        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None,
                    CultureInfo.InvariantCulture, out var number) ||
                number < 0)
            {
                return false;
            }

            numbers[i] = number;
        }

        version = new SemanticVersion(
            numbers[0], numbers[1], numbers[2], numbers[3]);
        return true;
    }

    public int CompareTo(SemanticVersion other)
    {
        var major = Major.CompareTo(other.Major);
        if (major != 0) return major;

        var minor = Minor.CompareTo(other.Minor);
        if (minor != 0) return minor;

        var patch = Patch.CompareTo(other.Patch);
        if (patch != 0) return patch;

        return Revision.CompareTo(other.Revision);
    }

    public override string ToString()
        => Revision == 0
            ? $"{Major}.{Minor}.{Patch}"
            : $"{Major}.{Minor}.{Patch}.{Revision}";
}
