namespace InputTracker.App.Tests;

public sealed class DeviceAliasUiTests
{
    [Fact]
    public void KeyboardAndMousePagesExposeBoundedSaveAndClearControls()
    {
        string root = FindRepositoryRoot();
        string views = Path.Combine(root, "src", "InputTracker.App", "Views");
        string xaml = File.ReadAllText(Path.Combine(views, "KeyboardPage.xaml"))
            + File.ReadAllText(Path.Combine(views, "MousePage.xaml"));
        string code = File.ReadAllText(Path.Combine(root, "src", "InputTracker.App", "DeviceAliasEditor.cs"));

        Assert.Contains("x:Name=\"KeyboardAliasInput\"", xaml);
        Assert.Contains("x:Name=\"MouseAliasInput\"", xaml);
        Assert.Equal(2, CountOccurrences(xaml, "MaxLength=\"128\""));
        Assert.Contains("SaveKeyboardAliasButton_Click", xaml);
        Assert.Contains("ClearKeyboardAliasButton_Click", xaml);
        Assert.Contains("SaveMouseAliasButton_Click", xaml);
        Assert.Contains("ClearMouseAliasButton_Click", xaml);
        Assert.Contains("SetDeviceAliasAsync", code);
    }

    [Theory]
    [InlineData("KeyboardPage.xaml.cs")]
    [InlineData("MousePage.xaml.cs")]
    public void SelectionChangeWaitsUntilAllAliasControlsExist(string file)
    {
        string root = FindRepositoryRoot();
        string code = File.ReadAllText(Path.Combine(root, "src", "InputTracker.App", "Views", file));
        int handler = code.IndexOf("private async void QuerySelection_Changed", StringComparison.Ordinal);
        int readinessGuard = code.IndexOf("if (_editor is null || _editor.IsUpdating) return;", handler, StringComparison.Ordinal);
        int editorUpdate = code.IndexOf("await _editor.SelectionChangedAsync();", handler, StringComparison.Ordinal);

        Assert.True(handler >= 0);
        Assert.True(readinessGuard > handler);
        Assert.True(editorUpdate > readinessGuard);
    }

    private static int CountOccurrences(string value, string expected)
    {
        int count = 0;
        int offset = 0;
        while ((offset = value.IndexOf(expected, offset, StringComparison.Ordinal)) >= 0)
        {
            count++;
            offset += expected.Length;
        }

        return count;
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "InputTracker.sln"))) return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Unable to locate InputTracker.sln.");
    }
}
