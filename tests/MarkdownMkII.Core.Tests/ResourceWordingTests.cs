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
}
