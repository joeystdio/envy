using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Envy.Core.Tests;

/// <summary>The generator behind the dialog's Generate button and envy add --secret --generate.</summary>
public class SecretGeneratorTests
{
    /// <summary>Repeatable randomness, so a failure can be replayed.</summary>
    static List<string> Samples(GeneratorOptions options, int count = 300)
    {
        var random = new Random(42);
        return [.. Enumerable.Range(0, count).Select(_ => SecretGenerator.Generate(options, random.Next))];
    }

    static bool IsSymbol(char c) => GeneratorOptions.SymbolSet.Contains(c);

    [Fact]
    public void DefaultPasswordHasEveryChosenSetAndNoSymbols()
    {
        foreach (var value in Samples(new GeneratorOptions()))
        {
            Assert.Equal(20, value.Length);
            Assert.Contains(value, char.IsAsciiLetterUpper);
            Assert.Contains(value, char.IsAsciiLetterLower);
            Assert.Contains(value, char.IsAsciiDigit);
            Assert.DoesNotContain(value, IsSymbol);
        }
    }

    [Fact]
    public void MinimumsAreMetAndRaiseTheLength()
    {
        var options = new GeneratorOptions { Length = 5, Symbols = true, MinNumbers = 9, MinSymbols = 9 };
        Assert.Equal(20, options.Normalized().Length);
        foreach (var value in Samples(options))
        {
            Assert.Equal(20, value.Length);
            Assert.True(value.Count(char.IsAsciiDigit) >= 9, value);
            Assert.True(value.Count(IsSymbol) >= 9, value);
        }
    }

    [Fact]
    public void AChosenSetGetsAtLeastOneEvenWithMinimumZero()
    {
        var options = new GeneratorOptions { Length = 5, Symbols = true, MinNumbers = 0, MinSymbols = 0 };
        foreach (var value in Samples(options))
        {
            Assert.Contains(value, char.IsAsciiDigit);
            Assert.Contains(value, IsSymbol);
        }
    }

    [Fact]
    public void OnlyChosenSetsAppear()
    {
        var options = new GeneratorOptions { Uppercase = false, Lowercase = false, Length = 30 };
        foreach (var value in Samples(options)) Assert.All(value, c => Assert.True(char.IsAsciiDigit(c), value));
    }

    [Fact]
    public void NoSetChosenFallsBackToLowercase()
    {
        var options = new GeneratorOptions { Uppercase = false, Lowercase = false, Numbers = false, Symbols = false };
        Assert.True(options.Normalized().Lowercase);
        foreach (var value in Samples(options)) Assert.All(value, c => Assert.True(char.IsAsciiLetterLower(c), value));
    }

    [Fact]
    public void AvoidAmbiguousLeavesOutLookalikes()
    {
        var options = new GeneratorOptions { AvoidAmbiguous = true, Length = 128 };
        foreach (var value in Samples(options, 100)) Assert.DoesNotContain(value, c => "IOl01".Contains(c));
        var all = string.Concat(Samples(options with { AvoidAmbiguous = false }, 100));
        Assert.All("IOl01", c => Assert.Contains(c, all));
    }

    [Fact]
    public void LengthIsClamped()
    {
        Assert.Equal(5, new GeneratorOptions { Length = 1 }.Normalized().Length);
        var options = new GeneratorOptions { Length = 500 };
        Assert.Equal(128, options.Normalized().Length);
        Assert.Equal(128, Samples(options, 1)[0].Length);
    }

    [Fact]
    public void ValuesDiffer()
    {
        var values = Samples(new GeneratorOptions(), 1000);
        Assert.Equal(values.Count, values.Distinct().Count());
        Assert.NotEqual(SecretGenerator.Generate(new GeneratorOptions()), SecretGenerator.Generate(new GeneratorOptions()));
    }

    [Fact]
    public void PassphraseUsesWordsAndSeparator()
    {
        var words = SecretGenerator.Words.ToHashSet();
        // Four of the words have a hyphen, like t-shirt.
        foreach (var value in Samples(new GeneratorOptions { Kind = GeneratorKind.Passphrase, Separator = " " }))
        {
            var parts = value.Split(' ');
            Assert.Equal(6, parts.Length);
            Assert.All(parts, part => Assert.Contains(part, words));
        }
    }

    [Fact]
    public void PassphraseCapitalizesAndAddsOneNumber()
    {
        var options = new GeneratorOptions { Kind = GeneratorKind.Passphrase, Words = 3, Separator = "_", Capitalize = true, IncludeNumber = true };
        foreach (var value in Samples(options))
        {
            var parts = value.Split('_');
            Assert.Equal(3, parts.Length);
            Assert.All(parts, part => Assert.True(char.IsAsciiLetterUpper(part[0]), value));
            Assert.Equal(1, value.Count(char.IsAsciiDigit));
            Assert.Single(parts, part => char.IsAsciiDigit(part[^1]));
        }
    }

    [Fact]
    public void PassphraseWithoutSeparatorAndClampedWords()
    {
        var options = new GeneratorOptions { Kind = GeneratorKind.Passphrase, Separator = "", Words = 50 };
        Assert.Equal(20, options.Normalized().Words);
        Assert.Equal("+", (options with { Separator = "+-" }).Normalized().Separator);
    }

    [Fact]
    public void KeysHaveTheirSizeAndEncoding()
    {
        foreach (var value in Samples(new GeneratorOptions { Kind = GeneratorKind.Key }, 50))
        {
            Assert.Equal(64, value.Length);
            Assert.All(value, c => Assert.Contains(c, "0123456789abcdef"));
        }
        foreach (var value in Samples(new GeneratorOptions { Kind = GeneratorKind.Key, Encoding = KeyEncoding.Base64, Bytes = 48 }, 50))
            Assert.Equal(48, Convert.FromBase64String(value).Length);
        foreach (var value in Samples(new GeneratorOptions { Kind = GeneratorKind.Key, Encoding = KeyEncoding.Base64Url, Bytes = 16 }, 50))
        {
            Assert.Equal(22, value.Length);
            Assert.DoesNotContain(value, c => "+/=".Contains(c));
            Assert.Equal(16, Convert.FromBase64String(value.Replace('-', '+').Replace('_', '/') + "==").Length);
        }
        Assert.Equal(32, new GeneratorOptions { Bytes = 30 }.Normalized().Bytes);
    }

    [Fact]
    public void Bits()
    {
        Assert.Equal(119, new GeneratorOptions().Bits); // 20 × log2(62)
        Assert.Equal(77, new GeneratorOptions { Kind = GeneratorKind.Passphrase }.Bits); // 6 × log2(7776)
        Assert.Equal(256, new GeneratorOptions { Kind = GeneratorKind.Key }.Bits);
    }

    /// <summary>The Mac app has its own copy of the list; both tests check the same digest.</summary>
    [Fact]
    public void WordListIsEffsLongList()
    {
        Assert.Equal(7776, SecretGenerator.Words.Length);
        Assert.Equal("abacus", SecretGenerator.Words[0]);
        Assert.Equal("zoom", SecretGenerator.Words[^1]);
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", SecretGenerator.Words)));
        Assert.Equal("abae49761b88f3f1ba31ef944bea1f61b795a3cd7e1cfb7d276ed45bf77967ba", Convert.ToHexStringLower(digest));
    }

    [Fact]
    public void OptionsRoundTripThroughJson()
    {
        var options = new GeneratorOptions { Kind = GeneratorKind.Key, Encoding = KeyEncoding.Base64Url, Words = 8 };
        var json = JsonSerializer.Serialize(options, EnvyJson.Default.GeneratorOptions);
        Assert.Contains("\"kind\": \"Key\"", json);
        Assert.DoesNotContain("bits", json);
        Assert.Equal(options, JsonSerializer.Deserialize(json, EnvyJson.Default.GeneratorOptions));
        // Options saved by an older version keep what they have and get defaults for the rest.
        Assert.Equal(new GeneratorOptions { Kind = GeneratorKind.Passphrase, Words = 4 },
            JsonSerializer.Deserialize("""{"kind":"Passphrase","words":4}""", EnvyJson.Default.GeneratorOptions));
    }
}
