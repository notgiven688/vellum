namespace Vellum;

/// <summary>
/// Stable key for ID scopes, widgets, containers and <see cref="Ui.RequestFocus(UiWidgetKind, UiId)"/>.
/// Construct one implicitly from
/// <see cref="string"/>, <see cref="int"/>, <see cref="long"/>, <see cref="ulong"/>, or
/// <see cref="System.Guid"/>, or call the <c>From*</c> factories explicitly.
/// </summary>
/// <remarks>
/// Keep the key's type and value stable across frames and focus requests. If an ID is derived
/// from editable text, changing that text creates a new widget identity and
/// Vellum will not carry over UI state such as focus, scroll positions, or
/// selected tabs.
/// </remarks>
public readonly struct UiId : System.IEquatable<UiId>
{
    internal readonly int Hash;
    private readonly bool _specified;

    internal bool IsSpecified => _specified;

    private UiId(int hash)
    {
        Hash = hash;
        _specified = true;
    }

    /// <summary>Creates a <see cref="UiId"/> from a character span.</summary>
    public static UiId FromString(System.ReadOnlySpan<char> value) => new(HashString(value));

    /// <summary>Creates a <see cref="UiId"/> from a string.</summary>
    public static UiId FromString(string value)
    {
        System.ArgumentNullException.ThrowIfNull(value);
        return FromString(value.AsSpan());
    }

    /// <summary>Creates a <see cref="UiId"/> from a 32-bit signed integer.</summary>
    public static UiId FromInt32(int value) => new(HashInt(value));

    /// <summary>Creates a <see cref="UiId"/> from a 64-bit signed integer.</summary>
    public static UiId FromInt64(long value) => new(HashLong(unchecked((ulong)value), SignedLongTag));

    /// <summary>Creates a <see cref="UiId"/> from a 64-bit unsigned integer.</summary>
    public static UiId FromUInt64(ulong value) => new(HashLong(value, UnsignedLongTag));

    /// <summary>Creates a <see cref="UiId"/> from a <see cref="System.Guid"/>.</summary>
    public static UiId FromGuid(System.Guid value) => new(HashGuid(value));

    /// <summary>Implicit conversion from <see cref="string"/>.</summary>
    public static implicit operator UiId(string? value) => value is null ? default : FromString(value);

    /// <summary>Implicit conversion from <see cref="int"/>.</summary>
    public static implicit operator UiId(int value) => FromInt32(value);

    /// <summary>Implicit conversion from <see cref="long"/>.</summary>
    public static implicit operator UiId(long value) => FromInt64(value);

    /// <summary>Implicit conversion from <see cref="ulong"/>.</summary>
    public static implicit operator UiId(ulong value) => FromUInt64(value);

    /// <summary>Implicit conversion from <see cref="System.Guid"/>.</summary>
    public static implicit operator UiId(System.Guid value) => FromGuid(value);

    /// <inheritdoc />
    public bool Equals(UiId other) => _specified == other._specified && Hash == other.Hash;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is UiId other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => _specified ? Hash : 0;

    /// <summary>Equality operator.</summary>
    public static bool operator ==(UiId left, UiId right) => left.Equals(right);

    /// <summary>Inequality operator.</summary>
    public static bool operator !=(UiId left, UiId right) => !left.Equals(right);

    // Prefix non-text keys with a tag outside the UTF-16 range. Otherwise e.g.
    // the integer 65 and the label "A" feed exactly the same data into FNV.
    private const uint IntTag = 0x10000;
    private const uint SignedLongTag = 0x10001;
    private const uint UnsignedLongTag = 0x10002;
    private const uint GuidTag = 0x10003;

    private static uint TypedSeed(uint tag) => unchecked((2166136261u ^ tag) * 16777619u);

    internal static int HashString(System.ReadOnlySpan<char> text)
    {
        unchecked
        {
            uint hash = 2166136261;
            for (int i = 0; i < text.Length; i++)
            {
                hash ^= text[i];
                hash *= 16777619;
            }

            return (int)hash;
        }
    }

    internal static int HashInt(int value)
    {
        unchecked
        {
            uint hash = TypedSeed(IntTag);
            hash ^= (uint)value;
            hash *= 16777619;
            return (int)hash;
        }
    }

    private static int HashLong(ulong bits, uint tag)
    {
        unchecked
        {
            uint hash = TypedSeed(tag);
            hash ^= (uint)bits;
            hash *= 16777619;
            hash ^= (uint)(bits >> 32);
            hash *= 16777619;
            return (int)hash;
        }
    }

    private static int HashGuid(System.Guid value)
    {
        System.Span<byte> bytes = stackalloc byte[16];
        value.TryWriteBytes(bytes);

        unchecked
        {
            uint hash = TypedSeed(GuidTag);
            foreach (byte b in bytes)
            {
                hash ^= b;
                hash *= 16777619;
            }

            return (int)hash;
        }
    }
}
