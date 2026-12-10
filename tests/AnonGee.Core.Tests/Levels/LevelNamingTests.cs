using AnonGee.Core.Levels;

namespace AnonGee.Core.Tests.Levels;

// Ported from tests/test_autolevel.py (ConventionTests, TemplateTests, ProhibitedCharacterTests).

public sealed class LevelNamingTests
{
    [Fact]
    public void Plain_numbering() =>
        Assert.Equal(["Level 4", "Level 5"], LevelNaming.LearnConvention(["Level 1", "Level 2", "Level 3"])!.NextNames(2));

    [Fact]
    public void Zero_padded_numbering() =>
        Assert.Equal(["L04", "L05"], LevelNaming.LearnConvention(["L01", "L02", "L03"])!.NextNames(2));

    [Fact]
    public void Padded_index_and_ordinal_together() =>
        Assert.Equal(
            ["04 4TH FLOOR LVL.", "05 5TH FLOOR LVL."],
            LevelNaming.LearnConvention(["01 1ST FLOOR LVL.", "02 2ND FLOOR LVL.", "03 3RD FLOOR LVL."])!.NextNames(2));

    [Fact]
    public void Ordinal_words() =>
        Assert.Equal(["Fourth Floor"], LevelNaming.LearnConvention(["First Floor", "Second Floor", "Third Floor"])!.NextNames(1));

    [Fact]
    public void Roman_numerals() =>
        Assert.Equal(["Level IV", "Level V"], LevelNaming.LearnConvention(["Level I", "Level II", "Level III"])!.NextNames(2));

    [Fact]
    public void A_step_of_more_than_one_is_kept() =>
        Assert.Equal(["Level 8", "Level 10"], LevelNaming.LearnConvention(["Level 2", "Level 4", "Level 6"])!.NextNames(2));

    [Fact]
    public void Unpatterned_names_return_nothing()
    {
        Assert.Null(LevelNaming.LearnConvention(["Ground", "Roof"]));
        Assert.Null(LevelNaming.LearnConvention(["Level 1"]));
        Assert.Null(LevelNaming.LearnConvention([]));
    }

    [Fact]
    public void Odd_names_do_not_break_the_majority_pattern() =>
        Assert.Equal(["Level 4"], LevelNaming.LearnConvention(["Site", "Level 1", "Level 2", "Level 3"])!.NextNames(1));

    [Fact]
    public void The_convention_describes_itself() =>
        Assert.Equal("continues \"Level 3\" from 4", LevelNaming.LearnConvention(["Level 1", "Level 2", "Level 3"])!.Describe());

    [Theory]
    [InlineData("Level {n}", 7, "Level 7")]
    [InlineData("L{nn}", 7, "L07")]
    [InlineData("L{nnn}", 7, "L007")]
    [InlineData("{ORDINAL} FLOOR", 2, "2ND FLOOR")]
    [InlineData("{ordinal} floor", 2, "2nd floor")]
    [InlineData("{Word} Floor", 3, "Third Floor")]
    [InlineData("Level {roman}", 4, "Level IV")]
    public void Index_tokens(string template, int index, string expected) =>
        Assert.Equal(expected, LevelNaming.RenderTemplate(template, index));

    [Fact]
    public void Elevation_tokens()
    {
        Assert.Equal("FFL 3.500", LevelNaming.RenderTemplate("FFL {elev_m}", 1, 3500.0));
        Assert.Equal("FFL 3500", LevelNaming.RenderTemplate("FFL {elev_mm}", 1, 3500.0));
        Assert.Equal("3.500", LevelNaming.RenderTemplate("{elev_m}", 1, 3500.0));
    }

    [Theory]
    [InlineData(11, "11TH")]
    [InlineData(12, "12TH")]
    [InlineData(13, "13TH")]
    [InlineData(21, "21ST")]
    public void Eleventh_through_thirteenth_use_th(int index, string expected) =>
        Assert.Equal(expected, LevelNaming.RenderTemplate("{ORDINAL}", index));

    [Fact]
    public void Unknown_tokens_survive_untouched() => Assert.Equal("Level {nope}", LevelNaming.RenderTemplate("Level {nope}", 1));

    [Theory]
    [InlineData("Level {n+1}", 3, "Level 4")]
    [InlineData("Level {n-1}", 3, "Level 2")]
    [InlineData("L{nn+1}", 9, "L10")]
    [InlineData("{nnn-2}", 5, "003")]
    [InlineData("{ORDINAL+1} FLOOR", 1, "2ND FLOOR")]
    [InlineData("{Word+2}", 1, "Third")]
    [InlineData("{roman+1}", 3, "IV")]
    [InlineData("{nn} {ORDINAL+1} FLOOR", 0, "00 1ST FLOOR")]
    [InlineData("{nn} {ORDINAL+1} FLOOR", 1, "01 2ND FLOOR")]
    [InlineData("Level {n-1}", 1, "Level 0")]
    [InlineData("Level {n-3}", 1, "Level -2")]
    public void Index_tokens_take_an_offset(string template, int index, string expected) =>
        Assert.Equal(expected, LevelNaming.RenderTemplate(template, index));

    [Theory]
    [InlineData("{n+}")]
    [InlineData("{n+x}")]
    [InlineData("{n+1.5}")]
    [InlineData("{+1}")]
    public void A_malformed_offset_is_left_as_typed(string template) => Assert.Equal(template, LevelNaming.RenderTemplate(template, 3));

    [Fact]
    public void Unique_name_avoids_collisions()
    {
        Assert.Equal("Level 1", LevelNaming.UniqueName("Level 1", ["Level 2"]));
        Assert.Equal("Level 1 (2)", LevelNaming.UniqueName("Level 1", ["level 1"]));
        Assert.Equal("Level 1 (3)", LevelNaming.UniqueName("Level 1", ["Level 1", "Level 1 (2)"]));
    }

    [Fact]
    public void Batch_rename_primitives()
    {
        Assert.Equal("B-Floor", LevelNaming.ApplyAffixes("Floor", prefix: "B-"));
        Assert.Equal("Floor LVL", LevelNaming.ApplyAffixes("Floor", suffix: " LVL"));
        Assert.Equal("New Floor", LevelNaming.ApplyAffixes("Old Floor", find: "Old", replace: "New"));
        Assert.Equal("FLOOR", LevelNaming.ApplyAffixes("floor", caseMode: NameCase.Upper));
        Assert.Equal("2Nd Floor", LevelNaming.ApplyAffixes("2ND FLOOR", caseMode: NameCase.Title));
    }

    [Fact]
    public void The_forbidden_set_is_the_one_revit_enforces()
    {
        foreach (var ch in "\\:{}[]|;<>?`~")
        {
            Assert.Contains(ch, LevelNaming.Prohibited);
        }
    }

    [Theory]
    [InlineData("00 GROUND LVL.")]
    [InlineData("01 1ST FLOOR LVL.")]
    [InlineData("Level 1")]
    [InlineData("L03 - Third Floor")]
    [InlineData("Roof (main)")]
    [InlineData("T.O.S. +3.500")]
    [InlineData("Level 1 (2)")]
    [InlineData("B1 Basement")]
    public void Ordinary_level_names_are_fine(string name) => Assert.True(LevelNaming.IsValidName(name).Ok);

    [Fact]
    public void Each_forbidden_character_is_caught()
    {
        foreach (var ch in LevelNaming.Prohibited)
        {
            var (ok, message) = LevelNaming.IsValidName($"Level {ch}1");
            Assert.False(ok);
            Assert.Contains("won't accept", message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void An_empty_name_is_caught(string? name) => Assert.False(LevelNaming.IsValidName(name).Ok);

    [Fact]
    public void Bad_characters_are_listed_once_each_in_order()
    {
        Assert.Equal(['{', '}'], LevelNaming.BadCharacters("a{b}c{d}"));
        Assert.Empty(LevelNaming.BadCharacters("clean"));
    }

    [Fact]
    public void Sanitize_strips_them_and_tidies_up()
    {
        Assert.Equal("Level 1", LevelNaming.SanitizeName("Level {1}"));
        Assert.Equal("A B", LevelNaming.SanitizeName("A  ;  B"));
        Assert.Equal("GF", LevelNaming.SanitizeName("  GF  "));
        Assert.Equal(string.Empty, LevelNaming.SanitizeName("~~~"));
    }

    [Fact]
    public void Roman_numerals_round_trip()
    {
        foreach (var value in new[] { 1, 4, 9, 14, 40, 90, 400, 1999, 3999 })
        {
            Assert.Equal(value, LevelNaming.FromRoman(LevelNaming.ToRoman(value)));
        }

        Assert.Null(LevelNaming.FromRoman("ABC"));
        Assert.Equal("0", LevelNaming.ToRoman(0));
    }
}
