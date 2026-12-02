using System.Security.Cryptography;
using System.Text.Json.Serialization;

namespace Envy.Core;

[JsonConverter(typeof(JsonStringEnumConverter<GeneratorKind>))]
public enum GeneratorKind { Password, Passphrase, Key }

[JsonConverter(typeof(JsonStringEnumConverter<KeyEncoding>))]
public enum KeyEncoding { Hex, Base64, Base64Url }

/// <summary>
/// How the generator makes a value: the options of a password manager's generator, plus keys for code that wants random
/// bytes. Kept by the app between uses (generator.json); not part of the settings file or backups.
/// </summary>
public sealed record GeneratorOptions
{
    public GeneratorKind Kind { get; set; } = GeneratorKind.Password;

    // Password
    public int Length { get; set; } = 20;
    public bool Uppercase { get; set; } = true;
    public bool Lowercase { get; set; } = true;
    public bool Numbers { get; set; } = true;
    public bool Symbols { get; set; }
    /// <summary>At least one of each chosen set is always included; these raise that for digits and symbols.</summary>
    public int MinNumbers { get; set; } = 1;
    public int MinSymbols { get; set; } = 1;
    /// <summary>Leaves out I, O, l, 0 and 1.</summary>
    public bool AvoidAmbiguous { get; set; }

    // Passphrase
    public int Words { get; set; } = 6;
    public string Separator { get; set; } = "-";
    public bool Capitalize { get; set; }
    /// <summary>Adds one digit to the end of one of the words.</summary>
    public bool IncludeNumber { get; set; }

    // Key
    public int Bytes { get; set; } = 32;
    public KeyEncoding Encoding { get; set; } = KeyEncoding.Hex;

    public const int MinLength = 5, MaxLength = 128, MaxMinimum = 9, MinWords = 3, MaxWords = 20, SeparatorLimit = 1;
    public static readonly int[] ByteSizes = [16, 24, 32, 48, 64];

    /// <summary>
    /// The options with every value in range: at least one character set (lowercase when none is chosen), a length that
    /// fits the minimums, and a key size from <see cref="ByteSizes"/>.
    /// </summary>
    public GeneratorOptions Normalized()
    {
        var o = this with { };
        if (!o.Uppercase && !o.Lowercase && !o.Numbers && !o.Symbols) o.Lowercase = true;
        o.MinNumbers = Math.Clamp(o.MinNumbers, 0, MaxMinimum);
        o.MinSymbols = Math.Clamp(o.MinSymbols, 0, MaxMinimum);
        o.Length = Math.Max(Math.Clamp(o.Length, MinLength, MaxLength), o.Required.Count);
        o.Words = Math.Clamp(o.Words, MinWords, MaxWords);
        o.Separator = o.Separator.Length > SeparatorLimit ? o.Separator[..SeparatorLimit] : o.Separator;
        if (!ByteSizes.Contains(o.Bytes)) o.Bytes = ByteSizes.MinBy(size => Math.Abs(size - o.Bytes));
        return o;
    }

    /// <summary>About how many bits of randomness a value made with these options has.</summary>
    [JsonIgnore]
    public int Bits
    {
        get
        {
            var o = Normalized();
            return o.Kind switch
            {
                GeneratorKind.Passphrase => (int)Math.Floor(o.Words * Math.Log2(SecretGenerator.Words.Length) + (o.IncludeNumber ? Math.Log2(10) + Math.Log2(o.Words) : 0)),
                GeneratorKind.Key => o.Bytes * 8,
                _ => (int)Math.Floor(o.Length * Math.Log2(o.Alphabet.Length)),
            };
        }
    }

    // Character sets

    const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ", AmbiguousUpper = "IO";
    const string Lower = "abcdefghijkmnopqrstuvwxyz", AmbiguousLower = "l";
    const string Digits = "23456789", AmbiguousDigits = "01";
    public const string SymbolSet = "!@#$%^&*";

    string UpperSet => Upper + (AvoidAmbiguous ? "" : AmbiguousUpper);
    string LowerSet => Lower + (AvoidAmbiguous ? "" : AmbiguousLower);
    string DigitSet => Digits + (AvoidAmbiguous ? "" : AmbiguousDigits);

    /// <summary>One set per character that must appear: one for each chosen set, more for the digit and symbol minimums.</summary>
    internal List<string> Required
    {
        get
        {
            var sets = new List<string>();
            if (Uppercase) sets.Add(UpperSet);
            if (Lowercase) sets.Add(LowerSet);
            if (Numbers) sets.AddRange(Enumerable.Repeat(DigitSet, Math.Max(1, MinNumbers)));
            if (Symbols) sets.AddRange(Enumerable.Repeat(SymbolSet, Math.Max(1, MinSymbols)));
            return sets;
        }
    }

    /// <summary>Every character a password may contain.</summary>
    internal string Alphabet => (Uppercase ? UpperSet : "") + (Lowercase ? LowerSet : "") + (Numbers ? DigitSet : "") + (Symbols ? SymbolSet : "");
}

/// <summary>Random values for secrets, from the system's secure random number generator.</summary>
public static partial class SecretGenerator
{
    /// <param name="next">A number from 0 up to (not including) its argument. Outside tests, leave it out: the default
    /// is the secure <see cref="RandomNumberGenerator.GetInt32(int)"/>.</param>
    public static string Generate(GeneratorOptions options, Func<int, int>? next = null)
    {
        next ??= RandomNumberGenerator.GetInt32;
        var o = options.Normalized();
        return o.Kind switch
        {
            GeneratorKind.Passphrase => Passphrase(o, next),
            GeneratorKind.Key => Key(o, next),
            _ => Password(o, next),
        };
    }

    static string Password(GeneratorOptions o, Func<int, int> next)
    {
        var characters = o.Required.Select(set => set[next(set.Length)]).ToList();
        var alphabet = o.Alphabet;
        while (characters.Count < o.Length) characters.Add(alphabet[next(alphabet.Length)]);
        // Fisher-Yates, so the required characters land anywhere.
        for (var i = characters.Count - 1; i > 0; i--)
        {
            var j = next(i + 1);
            (characters[i], characters[j]) = (characters[j], characters[i]);
        }
        return new string([.. characters]);
    }

    static string Passphrase(GeneratorOptions o, Func<int, int> next)
    {
        var chosen = Enumerable.Range(0, o.Words).Select(_ => Words[next(Words.Length)]).ToArray();
        if (o.Capitalize) chosen = [.. chosen.Select(w => char.ToUpperInvariant(w[0]) + w[1..])];
        if (o.IncludeNumber)
        {
            var index = next(chosen.Length);
            chosen[index] += next(10).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        return string.Join(o.Separator, chosen);
    }

    static string Key(GeneratorOptions o, Func<int, int> next)
    {
        var bytes = new byte[o.Bytes];
        for (var i = 0; i < bytes.Length; i++) bytes[i] = (byte)next(256);
        return o.Encoding switch
        {
            KeyEncoding.Base64 => Convert.ToBase64String(bytes),
            KeyEncoding.Base64Url => Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('='),
            _ => Convert.ToHexStringLower(bytes),
        };
    }
}
