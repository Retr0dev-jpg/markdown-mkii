namespace MarkdownMkII.Core.Tests;

public class ResourceWordingTests
{
    /// <summary>The downloaded recovery file tells the user which button activates the code.</summary>
    [Theory]
    [InlineData("it")]
    [InlineData("en-US")]
    public void Recovery_Instructions_Name_The_Confirmation_Button(string language)
    {
        var strings = AppSources.Catalog(language);
        Assert.Contains(strings["SecurityCodeSaved"], strings["RecoveryInstructions"], StringComparison.Ordinal);
    }

    /// <summary>The empty Favorites section names the menu item that adds a note to it.</summary>
    [Theory]
    [InlineData("it")]
    [InlineData("en-US")]
    public void Empty_Favorites_Name_The_Menu_Item(string language)
    {
        var strings = AppSources.Catalog(language);
        Assert.Contains(strings["LibraryStar.Label"], strings["ArchiveFavoritesEmpty"], StringComparison.Ordinal);
    }

    /// <summary>"Matches: {0}" reads correctly for any count, unlike "{0} matches" with one result.</summary>
    [Theory]
    [InlineData("it")]
    [InlineData("en-US")]
    public void Counts_Follow_A_Label(string language)
    {
        var strings = AppSources.Catalog(language);
        string[] counts = ["FindCount", "IssueCount", "StatusWordCount", "BulkSelected", "BulkConfirm", "BulkProgress", "SecurityDamagedNotes", "OrganizationNoteCount"];
        Assert.All(counts, key => Assert.Matches(@":\s\{0\}", strings[key]));
    }

    /// <summary>The View menu and Settings > Default view name the same layouts.</summary>
    [Theory]
    [InlineData("it")]
    [InlineData("en-US")]
    public void View_Modes_Have_One_Name(string language)
    {
        var strings = AppSources.Catalog(language);
        Assert.All(new[] { "Editor", "Preview", "Split", "SplitVertical" },
            mode => Assert.Equal(strings["SettingsOption." + mode], strings["CmdView" + mode + ".Label"]));
    }
}
