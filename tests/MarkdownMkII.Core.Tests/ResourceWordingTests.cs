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

    /// <summary>"Matches: {0}" reads correctly for any count, unlike "{0} matches" with one result.</summary>
    [Theory]
    [InlineData("it")]
    [InlineData("en-US")]
    public void Counts_Follow_A_Label(string language)
    {
        var strings = AppSources.Catalog(language);
        string[] counts = ["FindCount", "IssueCount", "BulkSelected", "BulkConfirm", "BulkProgress", "SecurityDamagedNotes"];
        Assert.All(counts, key => Assert.Matches(@":\s\{0\}", strings[key]));
    }
}
