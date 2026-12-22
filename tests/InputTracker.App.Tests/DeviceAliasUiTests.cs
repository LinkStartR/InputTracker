namespace InputTracker.App.Tests;

public sealed class DeviceAliasUiTests
{
    [Fact]
    public void AllDevicePagesUseSharedBoundedRenamePopup()
    {
        string root = FindRepositoryRoot();
        string views = Path.Combine(root, "src", "InputTracker.App", "Views");
        foreach (string page in new[] { "Keyboard", "Mouse", "Gamepad" })
        {
            string xaml = File.ReadAllText(Path.Combine(views, page + "Page.xaml"));
            Assert.Contains("<local:DeviceAliasPopup", xaml);
            Assert.DoesNotContain("<Popup ", xaml);
        }
        string markup = File.ReadAllText(Path.Combine(root, "src", "InputTracker.App", "Controls/DeviceAliasPopup.xaml"));
        Assert.Contains("MaxLength=\"128\"", markup);
        Assert.Contains("StaysOpen=\"False\"", markup);
        Assert.Contains("PlacementTarget=\"{Binding ElementName=Anchor}\"", markup);
        Assert.Contains("重置命名", markup);
        Assert.Contains("取消", markup);
        Assert.Contains("保存", markup);
        string popup = File.ReadAllText(Path.Combine(root, "src", "InputTracker.App", "Controls/DeviceAliasPopup.xaml.cs"));
        Assert.Contains("Key.Escape", popup);
        Assert.Contains("Key.Enter", popup);
        string editor = File.ReadAllText(Path.Combine(root, "src", "InputTracker.App", "Controls/DeviceAliasEditor.cs"));
        Assert.Contains("SetDeviceAliasAsync", editor);
        Assert.Contains("remove ? null : popup.Alias", editor);
    }

    [Fact]
    public void RefreshKeepsOpenDraftAndUpdatesDefaultNames()
    {
        string root = FindRepositoryRoot();
        string views = Path.Combine(root, "src", "InputTracker.App", "Views");
        string editor = File.ReadAllText(Path.Combine(root, "src", "InputTracker.App", "Controls/DeviceAliasEditor.cs"));
        Assert.Contains("if (!popup.IsOpen) popup.Alias", editor);
        Assert.Contains("popup.DefaultName = selected?.DefaultName", editor);
        Assert.Contains("if (previousId != SelectedId) popup.Close()", editor);
        string gamepad = File.ReadAllText(Path.Combine(views, "GamepadPage.Motion.cs"));
        Assert.True(gamepad.IndexOf("GamepadRenamePopup.DefaultName =", StringComparison.Ordinal)
            < gamepad.IndexOf("if (_renameId == id) return;", StringComparison.Ordinal));
        string rendering = File.ReadAllText(Path.Combine(views, "GamepadPage.Rendering.cs"));
        Assert.Contains("GamepadDeviceLabels.Create(catalog, useAliases: false)", rendering);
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
