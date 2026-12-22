using System.Globalization;
using System.Xml.Linq;

namespace InputTracker.App.Tests;

public sealed class UiPresentationTests
{
    [Theory]
    [InlineData("MainWindow.xaml", "MouseCanvasGrid")]
    [InlineData("MainWindow.xaml", "MousePlaybackPlayButton")]
    [InlineData("MainWindow.xaml", "MousePlaybackSpeedCombo")]
    [InlineData("MainWindow.xaml", "MouseRouteSummaryText")]
    [InlineData("MainWindow.xaml", "PreviewMouseDeletionButton")]
    [InlineData("MainWindow.xaml", "鼠标轨迹")]
    [InlineData("MainWindow.xaml", "移动路线")]
    [InlineData("MainWindow.xaml", "轨迹回放")]
    [InlineData("MainWindow.xaml.cs", "DrawMouseTrajectory")]
    [InlineData("MainWindow.xaml.cs", "ProjectMousePoint")]
    [InlineData("MainWindow.xaml.cs", "MousePlaybackTimer_Tick")]
    [InlineData("MainWindow.xaml.cs", "FormatMouseRoute")]
    [InlineData("App.xaml.cs", "MousePlaybackController")]
    [InlineData("ViewModels/DashboardViewModel.cs", "MousePoints")]
    [InlineData("ViewModels/DashboardViewModel.cs", "StreamMouseAsync")]
    [InlineData("Services/Storage/AppStorageCoordinator.cs", "StorageMouseTransition")]
    public void ProductUiAndRuntimeContainNoTrajectoryFeatureToken(string fileName, string forbidden)
    {
        string path = Path.Combine(FindRepositoryRoot(), "src", "InputTracker.App", fileName);
        Assert.DoesNotContain(forbidden, File.ReadAllText(path), StringComparison.Ordinal);
        if (fileName.StartsWith("MainWindow.", StringComparison.Ordinal))
        {
            string pattern = fileName.EndsWith(".cs", StringComparison.Ordinal) ? "*.cs" : "*.xaml";
            foreach (string view in new[] { "Views", "Controls" }.SelectMany(folder =>
                Directory.EnumerateFiles(Path.Combine(Path.GetDirectoryName(path)!, folder), pattern, SearchOption.AllDirectories)))
                Assert.DoesNotContain(forbidden, File.ReadAllText(view), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void MousePageShowsButtonCountsWithoutTrajectoryControls()
    {
        string windowXaml = ReadInterfaceMarkup();

        Assert.Contains("Header=\"鼠标\"", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("MouseCanvasGrid", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("MousePlaybackPlayButton", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("鼠标轨迹", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("移动路线", windowXaml, StringComparison.Ordinal);
    }

    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void NavigationShellExposesEveryRequiredPageWhileCollectionControlsRemainGlobal()
    {
        XDocument document = LoadXaml("MainWindow.xaml");
        XElement root = Assert.IsType<XElement>(document.Root);

        XElement navigation = FindNamedElement(root, "NavigationList");
        string[] destinations = navigation.DescendantsAndSelf()
            .Select(element => (string?)element.Attribute("Tag"))
            .Where(tag => !string.IsNullOrWhiteSpace(tag))
            .Cast<string>()
            .ToArray();

        Assert.Contains("Overview", destinations);
        Assert.Contains("KeyboardHeatmap", destinations);
        Assert.Contains("MouseButtons", destinations);
        Assert.DoesNotContain("MousePlayback", destinations);
        Assert.Contains("DataTools", destinations);
        Assert.Contains("Settings", destinations);
        Assert.Contains("Privacy", destinations);

        XElement globalBar = FindNamedElement(root, "GlobalCollectionBar");
        XElement pageContent = FindNamedElement(root, "PageContentHost");
        Assert.DoesNotContain(globalBar, pageContent.DescendantsAndSelf());
        Assert.DoesNotContain(pageContent, globalBar.AncestorsAndSelf());
        Assert.Contains(globalBar.DescendantsAndSelf(), element => HasName(element, "StatusLabel"));
        Assert.DoesNotContain(globalBar.DescendantsAndSelf(), element => HasName(element, "StatusExplanation"));
        Assert.Contains(globalBar.DescendantsAndSelf(), element => HasName(element, "PauseButton"));
        Assert.Contains(globalBar.DescendantsAndSelf(), element => HasName(element, "ResumeButton"));
    }

    [Fact]
    public void ThemeResourcesUseDynamicIndirectionAndBothPalettesMeetWcagContrast()
    {
        XDocument appDocument = LoadXaml("App.xaml");
        XElement appRoot = Assert.IsType<XElement>(appDocument.Root);
        string appXaml = appDocument.ToString(SaveOptions.DisableFormatting);
        string windowXaml = ReadInterfaceMarkup();

        Assert.Contains("{DynamicResource", appXaml, StringComparison.Ordinal);
        Assert.Contains("{DynamicResource WindowBackgroundBrush}", windowXaml, StringComparison.Ordinal);
        Assert.Contains("{DynamicResource PrimaryTextBrush}", windowXaml, StringComparison.Ordinal);

        RgbColor lightBackground = ReadColor(appRoot, "LightWindowBackgroundColor");
        RgbColor lightText = ReadColor(appRoot, "LightPrimaryTextColor");
        RgbColor darkBackground = ReadColor(appRoot, "DarkWindowBackgroundColor");
        RgbColor darkText = ReadColor(appRoot, "DarkPrimaryTextColor");

        Assert.True(
            ContrastRatio(lightText, lightBackground) >= 4.5,
            $"Light theme ordinary text contrast was {ContrastRatio(lightText, lightBackground):F2}:1.");
        Assert.True(
            ContrastRatio(darkText, darkBackground) >= 4.5,
            $"Dark theme ordinary text contrast was {ContrastRatio(darkText, darkBackground):F2}:1.");
    }

    [Fact]
    public void GamepadHeatSpotUsesStyleDrivenDynamicFillForEveryHeatLevel()
    {
        XElement root = Assert.IsType<XElement>(LoadXaml("Themes/Devices.xaml").Root);
        XElement template = root.Descendants(Presentation + "DataTemplate")
            .Single(element => (string?)element.Attribute(Xaml + "Key") == "GamepadHeatmapPositionTemplate");
        XElement ellipse = template.Descendants(Presentation + "Ellipse")
            .Single(element => HasName(element, "HeatSpot"));
        XElement style = Assert.IsType<XElement>(ellipse.Element(Presentation + "Ellipse.Style")?
            .Element(Presentation + "Style"));

        Assert.Null(ellipse.Attribute("Fill"));
        Assert.Null(ellipse.Attribute("Stroke"));
        Assert.Contains(style.Elements(Presentation + "Setter"), setter =>
            (string?)setter.Attribute("Property") == "Fill"
            && (string?)setter.Attribute("Value") == "{DynamicResource SubtleBackgroundBrush}");
        Assert.Contains(style.Elements(Presentation + "Setter"), setter =>
            (string?)setter.Attribute("Property") == "Stroke"
            && (string?)setter.Attribute("Value") == "{DynamicResource BorderBrush}");

        for (int level = 0; level < GamepadLayoutModel.HeatLevelCount; level++)
        {
            XElement trigger = style.Elements(Presentation + "Style.Triggers")
                .Single().Elements(Presentation + "DataTrigger")
                .Single(element => (string?)element.Attribute("Binding") == "{Binding HeatLevel}"
                    && (string?)element.Attribute("Value") == level.ToString(CultureInfo.InvariantCulture));
            XElement fill = trigger.Elements(Presentation + "Setter")
                .Single(setter => (string?)setter.Attribute("Property") == "Fill");

            Assert.Equal($"{{DynamicResource HeatmapLevel{level}Brush}}", (string?)fill.Attribute("Value"));
        }
    }

    [Fact]
    public void GamepadCentreKeyIsDecorativeAndCarriesNoStatistics()
    {
        XElement root = Assert.IsType<XElement>(LoadXaml("Views/GamepadPage.xaml").Root);
        XElement canvas = root.Descendants(Presentation + "Canvas")
            .Single(element => element.Elements(Presentation + "ItemsControl")
                .Any(items => HasName(items, "GamepadHeatmapItems")));

        XElement centre = canvas.Elements(Presentation + "Border")
            .Single(element => HasName(element, "GamepadCentreKey"));
        string markup = centre.ToString(SaveOptions.DisableFormatting);

        Assert.DoesNotContain("Binding", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("HeatLevel", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("ToolTip", markup, StringComparison.Ordinal);
        Assert.DoesNotContain("AccessibleLabel", markup, StringComparison.Ordinal);
        Assert.Equal("False", (string?)centre.Attribute("IsHitTestVisible"));
        Assert.Contains("{DynamicResource AccentBrush}", markup, StringComparison.Ordinal);
    }

    [Fact]
    public void GamepadConfirmationUsesThemeAwareExplicitChoiceAndPreservesDisclosure()
    {
        XDocument document = LoadXaml("Views/Dialogs/GamepadConfirmationWindow.xaml");
        XElement window = Assert.IsType<XElement>(document.Root);
        string xaml = document.ToString(SaveOptions.DisableFormatting);
        XElement confirm = FindNamedElement(window, "ConfirmButton");
        XElement cancel = FindNamedElement(window, "CancelButton");
        XElement message = FindNamedElement(window, "DialogMessageText");
        string gamepadActions = File.ReadAllText(Path.Combine(
            FindRepositoryRoot(), "src", "InputTracker.App", "Views", "GamepadPage.xaml.cs"));
        gamepadActions = gamepadActions[
            gamepadActions.IndexOf("private async void GamepadDetectDevicesButton_Click", StringComparison.Ordinal)..
            gamepadActions.IndexOf("private GamepadDeviceChoice? SelectedGamepad", StringComparison.Ordinal)];

        Assert.Equal("None", (string?)window.Attribute("WindowStyle"));
        Assert.Contains("WindowChrome.WindowChrome", xaml, StringComparison.Ordinal);
        Assert.Contains("{DynamicResource WindowBackgroundBrush}", xaml, StringComparison.Ordinal);
        Assert.Contains("{DynamicResource PrimaryTextBrush}", xaml, StringComparison.Ordinal);
        Assert.Contains("{DynamicResource SecondaryTextBrush}", xaml, StringComparison.Ordinal);
        Assert.Contains("{DynamicResource AccentBrush}", xaml, StringComparison.Ordinal);
        Assert.Equal("True", (string?)cancel.Attribute("IsCancel"));
        Assert.Null(confirm.Attribute("IsDefault"));
        Assert.Equal("Wrap", (string?)message.Attribute("TextWrapping"));
        Assert.Contains("本机数据文件", gamepadActions, StringComparison.Ordinal);
        Assert.Contains("不保存摇杆轨迹或扳机行程", gamepadActions, StringComparison.Ordinal);
        Assert.Contains("暂不授权", gamepadActions, StringComparison.Ordinal);
        Assert.Contains("保存校准", gamepadActions, StringComparison.Ordinal);
        Assert.Contains("启用统计", gamepadActions, StringComparison.Ordinal);
        Assert.Equal(6, CountOccurrences(gamepadActions, "new GamepadConfirmationWindow("));
        Assert.DoesNotContain("MessageBox", gamepadActions, StringComparison.Ordinal);
    }

    [Fact]
    public void ComboBoxTemplateUsesThemeResourcesForClosedAndPopupSurfaces()
    {
        string windowXaml = ReadInterfaceMarkup();

        Assert.Contains("TargetType=\"ComboBox\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("{DynamicResource CardBackgroundBrush}", windowXaml, StringComparison.Ordinal);
        Assert.Contains("Foreground=\"{DynamicResource PrimaryTextBrush}\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("TextElement.Foreground=\"{TemplateBinding Foreground}\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("ContentTemplateSelector=\"{TemplateBinding ItemTemplateSelector}\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("ContentTemplateSelector=\"{TemplateBinding ContentTemplateSelector}\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"PART_Popup\"", windowXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void CaptionsStayReadableWithTheApplicationFont()
    {
        string windowXaml = ReadInterfaceMarkup();

        Assert.DoesNotContain("FontSize=\"10\"", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("FontSize=\"11\"", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Property=\"FontSize\" Value=\"11\"", windowXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void VisualShellUsesDedicatedNavigationPaletteAndRestrainedElevation()
    {
        string appXaml = LoadXaml("App.xaml").ToString(SaveOptions.DisableFormatting);
        string windowXaml = ReadInterfaceMarkup();

        Assert.Contains("x:Key=\"SidebarTextBrush\"", appXaml, StringComparison.Ordinal);
        Assert.Contains("x:Key=\"SidebarMutedTextBrush\"", appXaml, StringComparison.Ordinal);
        Assert.Contains("x:Key=\"SidebarSelectionBrush\"", appXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("CardShadowEffect", windowXaml, StringComparison.Ordinal);
        Assert.Contains("Effect=\"{x:Null}\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("TargetType=\"Expander\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("Foreground=\"{DynamicResource PrimaryTextBrush}\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("RelativeSource TemplatedParent", windowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"NavigationGlyph\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"PART_SelectedContentHost\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("ContentSource=\"SelectedContent\" TextElement.Foreground=\"{DynamicResource PrimaryTextBrush}\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("Header=\"鼠标\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"GlobalCollectionBar\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"DirectoryText\"", windowXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void LightThemeUsesALightReadableNavigationSurface()
    {
        UiThemePalette palette = UiThemeCatalog.Light;
        RgbColor background = ParseColor(palette.SidebarBackground);
        RgbColor normalText = ParseColor(palette.SidebarMutedText);
        RgbColor selectedBackground = ParseColor(palette.SidebarSelection);
        RgbColor selectedText = ParseColor(palette.SidebarText);

        Assert.True(RelativeLuminance(background) >= 0.80, "Light navigation background must remain visibly light.");
        Assert.True(ContrastRatio(normalText, background) >= 4.5);
        Assert.True(ContrastRatio(selectedText, selectedBackground) >= 4.5);
    }

    [Fact]
    public void ApplicationTypographyUsesWenKaiWithWindowsFallbacks()
    {
        string appXaml = LoadXaml("App.xaml").ToString(SaveOptions.DisableFormatting);
        string windowXaml = ReadInterfaceMarkup();

        Assert.Contains("x:Key=\"AppTextFontFamily\"", appXaml, StringComparison.Ordinal);
        Assert.Contains("LXGW WenKai, Segoe UI Variable Text, Noto Sans SC, Microsoft YaHei UI, Microsoft YaHei, Segoe UI", appXaml, StringComparison.Ordinal);
        Assert.Contains("LXGW WenKai, Bahnschrift, Segoe UI Variable Display, Segoe UI", appXaml, StringComparison.Ordinal);
        Assert.Contains("FontFamily=\"{DynamicResource MetricFontFamily}\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("FontFamily=\"{DynamicResource AppTextFontFamily}\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("FontSize=\"14\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("TextOptions.TextFormattingMode=\"Ideal\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("FontSize=\"14\"", LoadXaml("Views/Dialogs/ConsentWindow.xaml").ToString(SaveOptions.DisableFormatting), StringComparison.Ordinal);
        Assert.Contains("Property=\"FontSize\" Value=\"14\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("Property=\"FontSize\" Value=\"13\"", windowXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void NormalPageDescriptionsAvoidImplementationJargon()
    {
        string windowXaml = ReadInterfaceMarkup();

        Assert.Contains("键鼠按键占比", windowXaml, StringComparison.Ordinal);
        Assert.Contains("颜色由左向右表示使用频率从低到高。", windowXaml, StringComparison.Ordinal);
        Assert.Contains("改名保留原记录。无序列号的同型号设备重连后可能无法区分。", windowXaml, StringComparison.Ordinal);
        Assert.Contains("预览删除数量。删除前会自动创建完整备份。", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Storage", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("固定快照", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("完整枚举后的有界显示", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("未识别的扫描码", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("统计归属", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("实体按键", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("敏感操作", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("影响范围", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("只统计次数，不查看内容", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("只记使用次数，不记输入内容", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("这里只记录各个按键用了多少次", windowXaml, StringComparison.Ordinal);
        Assert.Contains("颜色由左向右表示使用频率从低到高。", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("颜色由左向右表示使用频率从低到高。不会保存", windowXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void DateRangesAreIndependentAndDeletionCanIncludeKeyboardAndMouse()
    {
        string windowXaml = ReadInterfaceMarkup();

        Assert.Contains("x:Name=\"DeletionKindSelector\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("Content=\"键盘统计\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("Content=\"鼠标按键统计\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("Content=\"键盘和鼠标\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("Content=\"手柄按键与摇杆\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"DeletionKeyboardDeviceSelector\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"DeletionMouseDeviceSelector\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"DeletionGamepadDeviceSelector\"", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("设备沿用键盘热力图或鼠标按键页中当前选择的设备", windowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"ViewDateRangePicker\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"DeletionDateRangePicker\"", windowXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<DatePicker", windowXaml, StringComparison.Ordinal);
        string pickerXaml = LoadXaml("Controls/DateRangePicker.xaml").ToString(SaveOptions.DisableFormatting);
        Assert.Contains("x:Name=\"PickerPopup\"", pickerXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"DayItems\"", pickerXaml, StringComparison.Ordinal);
        Assert.Contains("Content=\"取消\"", pickerXaml, StringComparison.Ordinal);
        Assert.Contains("Content=\"确定\"", pickerXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("<DatePicker", pickerXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("Calendar ", pickerXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("鼠标轨迹", windowXaml, StringComparison.Ordinal);

        string windowCode = File.ReadAllText(Path.Combine(
            FindRepositoryRoot(), "src", "InputTracker.App", "Views", "DataToolsPage.xaml.cs"));
        Assert.Contains("DeletionKeyboardDeviceSelector.SelectedValue", windowCode, StringComparison.Ordinal);
        Assert.Contains("DeletionMouseDeviceSelector.SelectedValue", windowCode, StringComparison.Ordinal);
    }

    [Fact]
    public void DefaultKeyboardLayoutCoversMainModifiersNavigationArrowsAndNumpad()
    {
        KeyboardLayoutModel layout = KeyboardLayoutModel.CreateDefault();

        Assert.Equal(KeyboardRegion.Main, layout.Resolve(0x1E, isE0: false, isE1: false).Region); // A
        Assert.Equal(KeyboardRegion.Main, layout.Resolve(0x39, isE0: false, isE1: false).Region); // Space
        Assert.Equal(KeyboardRegion.Modifier, layout.Resolve(0x1D, isE0: false, isE1: false).Region); // Left Ctrl
        Assert.Equal(KeyboardRegion.Modifier, layout.Resolve(0x1D, isE0: true, isE1: false).Region); // Right Ctrl
        Assert.Equal(KeyboardRegion.Navigation, layout.Resolve(0x52, isE0: true, isE1: false).Region); // Insert
        Assert.Equal(KeyboardRegion.Arrow, layout.Resolve(0x48, isE0: true, isE1: false).Region); // Up
        Assert.Equal(KeyboardRegion.Numpad, layout.Resolve(0x48, isE0: false, isE1: false).Region); // Numpad 8
    }

    [Fact]
    public void KeyboardIdentityKeepsE0E1DistinctAndUnknownKeysVisible()
    {
        KeyboardLayoutModel layout = KeyboardLayoutModel.CreateDefault();

        KeyboardLayoutKey plain = layout.Resolve(0x1D, isE0: false, isE1: false);
        KeyboardLayoutKey e0 = layout.Resolve(0x1D, isE0: true, isE1: false);
        KeyboardLayoutKey e1 = layout.Resolve(0x1D, isE0: false, isE1: true);
        KeyboardLayoutKey unknown = layout.Resolve(0x7F, isE0: true, isE1: false);

        Assert.NotEqual(plain.Identity, e0.Identity);
        Assert.NotEqual(plain.Identity, e1.Identity);
        Assert.NotEqual(e0.Identity, e1.Identity);
        Assert.False(unknown.IsKnown);
        Assert.Equal((ushort)0x7F, unknown.Identity.MakeCode);
        Assert.True(unknown.Identity.IsE0);
        Assert.False(unknown.Identity.IsE1);
        Assert.False(string.IsNullOrWhiteSpace(unknown.Label));
    }

    [Fact]
    public void HeatScaleHasAtLeastFiveMonotonicLevelsAndSeparatesZeroFromActivity()
    {
        Assert.True(KeyboardHeatScale.LevelCount >= 5);

        int[] levels = [
            KeyboardHeatScale.GetLevel(0, 100),
            KeyboardHeatScale.GetLevel(1, 100),
            KeyboardHeatScale.GetLevel(10, 100),
            KeyboardHeatScale.GetLevel(50, 100),
            KeyboardHeatScale.GetLevel(100, 100)
        ];

        Assert.Equal(0, levels[0]);
        Assert.True(levels[1] > levels[0]);
        Assert.Equal(levels.Order().ToArray(), levels);
        Assert.All(levels, level => Assert.InRange(level, 0, KeyboardHeatScale.LevelCount - 1));
        Assert.Equal(KeyboardHeatScale.LevelCount - 1, levels[^1]);
    }

    [Fact]
    public void HeatmapPresentationPreservesKnownAndUnknownPhysicalKeyAggregates()
    {
        KeyboardLayoutModel layout = KeyboardLayoutModel.CreateDefault();
        HeatmapCell knownAggregate = new(
            MakeCode: 0x1E,
            IsE0: false,
            IsE1: false,
            PressCount: 17,
            HoldDurationMicroseconds: 280_000);
        HeatmapCell unknownAggregate = new(
            MakeCode: 0x7F,
            IsE0: true,
            IsE1: false,
            PressCount: 3,
            HoldDurationMicroseconds: 45_000);

        KeyboardHeatmapPresentation presentation = KeyboardHeatmapPresentation.Create(
            layout,
            [knownAggregate, unknownAggregate]);

        KeyboardHeatmapKey known = Assert.Single(
            presentation.PhysicalKeys,
            key => key.Identity == new KeyboardKeyIdentity(0x1E, IsE0: false, IsE1: false));
        Assert.True(known.IsKnown);
        Assert.Equal(17, known.PressCount);
        Assert.Equal(280_000, known.HoldDurationMicroseconds);
        Assert.True(known.HeatLevel > 0);

        KeyboardHeatmapKey unknown = Assert.Single(presentation.OtherKeys);
        Assert.False(unknown.IsKnown);
        Assert.Equal(new KeyboardKeyIdentity(0x7F, IsE0: true, IsE1: false), unknown.Identity);
        Assert.Equal(3, unknown.PressCount);
        Assert.Equal(45_000, unknown.HoldDurationMicroseconds);
        Assert.True(unknown.HeatLevel > 0);
    }

    [Fact]
    public void EveryHeatmapPaletteLevelKeepsLabelsReadableInLightAndDarkThemes()
    {
        foreach ((string name, UiThemePalette palette) in new[]
        {
            ("Light", UiThemeCatalog.Light),
            ("Dark", UiThemeCatalog.Dark)
        })
        {
            Assert.Equal(KeyboardHeatScale.LevelCount, palette.HeatFills.Count);
            Assert.Equal(KeyboardHeatScale.LevelCount, palette.HeatTexts.Count);

            for (int level = 0; level < KeyboardHeatScale.LevelCount; level++)
            {
                RgbColor fill = ParseColor(palette.HeatFills[level]);
                RgbColor text = ParseColor(palette.HeatTexts[level]);
                double ratio = ContrastRatio(text, fill);

                Assert.True(
                    ratio >= 4.5,
                    $"{name} heat level {level} label contrast was {ratio:F2}:1.");
            }
        }
    }

    [Fact]
    public void InteractiveTemplatesExposeAnExplicitTwoPixelKeyboardFocusRing()
    {
        string windowXaml = ReadInterfaceMarkup();
        string pickerXaml = LoadXaml("Controls/DateRangePicker.xaml").ToString(SaveOptions.DisableFormatting);

        Assert.Contains("TargetName=\"CaptionButtonBackground\" Property=\"BorderThickness\" Value=\"2\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("TargetName=\"NavigationChrome\" Property=\"BorderThickness\" Value=\"2\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("TargetName=\"ExpanderHeaderChrome\" Property=\"BorderThickness\" Value=\"2\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("TargetName=\"ComboBoxFocusRing\" Property=\"BorderThickness\" Value=\"2\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("Property=\"IsKeyboardFocusWithin\" Value=\"True\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("TargetName=\"Chrome\" Property=\"BorderThickness\" Value=\"2\"", pickerXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void InteractiveTemplatesExposeDisabledAndPressFeedbackStates()
    {
        XElement window = Assert.IsType<XElement>(LoadXaml("Themes/Navigation.xaml").Root);
        string windowXaml = ReadInterfaceMarkup();
        string consentXaml = LoadXaml("Views/Dialogs/ConsentWindow.xaml").ToString(SaveOptions.DisableFormatting);
        string gamepadXaml = LoadXaml("Views/Dialogs/GamepadConfirmationWindow.xaml").ToString(SaveOptions.DisableFormatting);

        Assert.Contains("TargetName=\"CaptionButtonBackground\" Property=\"Opacity\" Value=\"0.4\"", windowXaml, StringComparison.Ordinal);

        XElement navigationTemplate = window.Descendants(Presentation + "ControlTemplate")
            .Single(element => (string?)element.Attribute("TargetType") == "TabItem");
        XElement navigationTriggers = navigationTemplate.Elements(Presentation + "ControlTemplate.Triggers").Single();
        string navigationTriggerMarkup = navigationTriggers.ToString(SaveOptions.DisableFormatting);
        Assert.Contains("RoutedEvent=\"PreviewMouseDown\"", navigationTriggerMarkup, StringComparison.Ordinal);
        Assert.Contains("RoutedEvent=\"PreviewMouseUp\"", navigationTriggerMarkup, StringComparison.Ordinal);
        Assert.Contains("RoutedEvent=\"MouseLeave\"", navigationTriggerMarkup, StringComparison.Ordinal);
        XElement navigationPress = navigationTriggers.Elements(Presentation + "EventTrigger")
            .Single(trigger => (string?)trigger.Attribute("RoutedEvent") == "PreviewMouseDown");
        Assert.Contains("NavigationChrome", navigationPress.ToString(SaveOptions.DisableFormatting), StringComparison.Ordinal);

        Assert.Contains("TargetName=\"ButtonChrome\" Property=\"Opacity\" Value=\"0.4\"", consentXaml, StringComparison.Ordinal);
        Assert.Contains("TargetName=\"ButtonChrome\" Property=\"Opacity\" Value=\"0.4\"", gamepadXaml, StringComparison.Ordinal);
        Assert.Contains("Property=\"IsEnabled\" Value=\"False\"", consentXaml, StringComparison.Ordinal);
        Assert.Contains("Property=\"IsEnabled\" Value=\"False\"", gamepadXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void ThemeChoiceButtonsShowTheActiveTheme()
    {
        string windowXaml = ReadInterfaceMarkup();
        string code = File.ReadAllText(Path.Combine(
            FindRepositoryRoot(), "src", "InputTracker.App", "Views", "SettingsPage.xaml.cs"));

        Assert.Contains("x:Name=\"LightThemeButton\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"SystemThemeButton\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"DarkThemeButton\"", windowXaml, StringComparison.Ordinal);
        Assert.Contains("LightThemeButton.Style = (Style)FindResource(", code, StringComparison.Ordinal);
        Assert.Contains("DarkThemeButton.Style = (Style)FindResource(", code, StringComparison.Ordinal);
        Assert.Contains("theme == UiThemeKind.Light ? \"SoftButtonStyle\" : \"QuietButtonStyle\"", code, StringComparison.Ordinal);
        Assert.Contains("theme == UiThemeKind.Dark ? \"SoftButtonStyle\" : \"QuietButtonStyle\"", code, StringComparison.Ordinal);
    }

    [Fact]
    public void OverviewEmptyStatesShareTheSpaceReservedForFiveRankingRows()
    {
        var overview = LoadXaml("Views/OverviewPage.xaml").Root!;
        var row = overview.Descendants().Single(element => element.Name.LocalName == "DataTemplate"
            && element.Attributes().Any(attribute => attribute.Value == "RankRow")).Elements().Single();
        foreach (string kind in new[] { "Keyboard", "Mouse" })
        {
            var area = FindNamedElement(overview, kind + "Ranking").Parent!;
            Assert.Equal("Grid", area.Name.LocalName);
            Assert.Same(area, FindNamedElement(overview, kind + "Empty").Parent);
            Assert.Equal(5 * (int)row.Attribute("Height")!, (int)area.Attribute("MinHeight")!);
        }
    }

    [Fact]
    public void OverviewHasCompactDeviceSelectorsAndGamepadCount()
    {
        var overview = LoadXaml("Views/OverviewPage.xaml").Root!;
        foreach (string kind in new[] { "Keyboard", "Mouse", "Gamepad" })
        {
            var filter = FindNamedElement(overview, kind + "Filter");
            Assert.Equal("ComboBox", filter.Name.LocalName);
            Assert.Equal("{StaticResource OverviewSelector}", (string?)filter.Attribute("Style"));
            Assert.Equal("TextBlock", FindNamedElement(overview, $"Overview{kind}Count").Name.LocalName);
        }
    }

    [Fact]
    public void OverviewAndKeyboardShareKeyGeometryAndReadableLabels()
    {
        var overview = LoadXaml("Views/OverviewPage.xaml").Root!;
        var keyboard = LoadXaml("Views/KeyboardPage.xaml").Root!;
        Assert.Equal("{StaticResource PhysicalKeyboard}", (string?)FindNamedElement(overview, "OverviewHeatmap").Attribute("Style"));
        Assert.Equal("{StaticResource PhysicalKeyboard}", (string?)FindNamedElement(keyboard, "HeatmapItems").Attribute("Style"));
        Assert.Equal("{StaticResource KeyboardKeyTemplate}", (string?)FindNamedElement(overview, "OverviewHeatmap").Attribute("ItemTemplate"));
        Assert.Equal("{StaticResource KeyboardKeyTemplate}", (string?)FindNamedElement(keyboard, "HeatmapItems").Attribute("ItemTemplate"));
        Assert.Equal("Top", (string?)FindNamedElement(LoadXaml("MainWindow.xaml").Root!, "NavigationList").Attribute("TabStripPlacement"));
    }

    [Fact]
    public void PhysicalKeyCapsFitTheCanvasWithoutOverlapping()
    {
        var keys = KeyboardLayoutModel.CreateDefault().Keys;
        foreach (var key in keys)
        {
            Assert.InRange(key.X, 0, KeyboardLayoutModel.CanvasWidth - key.Width);
            Assert.InRange(key.Y, 0, KeyboardLayoutModel.CanvasHeight - key.Height);
            foreach (var other in keys.Where(other => other.Identity != key.Identity))
                Assert.True(key.X + key.Width <= other.X || other.X + other.Width <= key.X
                    || key.Y + key.Height <= other.Y || other.Y + other.Height <= key.Y,
                    $"{key.Label} overlaps {other.Label}");
        }
    }

    [Fact]
    public void OverviewRanksFiveKeysAndUsesDisplaySideButtonOrder()
    {
        var heatmap = KeyboardHeatmapPresentation.Create(KeyboardLayoutModel.CreateDefault(),
            Enumerable.Range(1, 6).Select(i => new HeatmapCell((ushort)(i + 1), false, false, i, 0)).ToArray());
        var overview = OverviewPresentation.Create(heatmap, new MouseButtonCounts(8, 1, 0, 4, 2));

        Assert.Equal(5, overview.KeyboardRanking.Count);
        Assert.Equal("6", overview.KeyboardRanking[0].Count);
        Assert.Equal(0.5, overview.KeyboardRanking[3].Ratio);
        Assert.Equal(15L, overview.MouseCount);
        Assert.Equal(new[] { "左键", "X1", "X2", "右键", "中键" }, overview.MouseRanking.Select(row => row.Label));
        Assert.Equal(0.5, overview.MouseRanking[1].Ratio);
    }

    [Fact]
    public void OverviewDistinguishesMissingMouseFromZeroCounts()
    {
        var empty = KeyboardHeatmapPresentation.Create(KeyboardLayoutModel.CreateDefault(), []);
        var missing = OverviewPresentation.Create(empty, null);
        var idle = OverviewPresentation.Create(empty, MouseButtonCounts.Empty);

        Assert.Empty(missing.KeyboardRanking);
        Assert.Empty(missing.MouseRanking);
        Assert.Null(missing.MouseCount);
        Assert.Empty(idle.MouseRanking);
        Assert.Equal(0L, idle.MouseCount);
    }

    private static string ReadInterfaceMarkup()
    {
        string directory = Path.Combine(FindRepositoryRoot(), "src", "InputTracker.App");
        var files = Directory.EnumerateFiles(Path.Combine(directory, "Views"), "*.xaml")
            .Concat(Directory.EnumerateFiles(Path.Combine(directory, "Controls"), "*.xaml"))
            .Concat(Directory.EnumerateFiles(Path.Combine(directory, "Themes"), "*.xaml"))
            .Prepend(Path.Combine(directory, "MainWindow.xaml"));
        return string.Join(Environment.NewLine, files.Select(path =>
            XDocument.Load(path).ToString(SaveOptions.DisableFormatting)));
    }

    private static XDocument LoadXaml(string fileName) =>
        XDocument.Load(Path.Combine(FindRepositoryRoot(), "src", "InputTracker.App", fileName));

    private static XElement FindNamedElement(XElement root, string name) =>
        root.DescendantsAndSelf().Single(element => HasName(element, name));

    private static bool HasName(XElement element, string name) =>
        string.Equals((string?)element.Attribute(Xaml + "Name"), name, StringComparison.Ordinal);

    private static int CountOccurrences(string text, string value)
    {
        int count = 0;
        int position = 0;
        while ((position = text.IndexOf(value, position, StringComparison.Ordinal)) >= 0)
        {
            count++;
            position += value.Length;
        }

        return count;
    }

    private static RgbColor ReadColor(XElement root, string key)
    {
        XElement element = root.Descendants()
            .Single(candidate => string.Equals((string?)candidate.Attribute(Xaml + "Key"), key, StringComparison.Ordinal));
        Assert.Equal(Presentation + "Color", element.Name);
        return ParseColor(element.Value);
    }

    private static RgbColor ParseColor(string source)
    {
        string value = source.Trim().TrimStart('#');
        if (value.Length == 8)
        {
            value = value[2..];
        }

        Assert.Equal(6, value.Length);
        return new RgbColor(
            byte.Parse(value[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(value.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            byte.Parse(value.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    private static double ContrastRatio(RgbColor foreground, RgbColor background)
    {
        double lighter = Math.Max(RelativeLuminance(foreground), RelativeLuminance(background));
        double darker = Math.Min(RelativeLuminance(foreground), RelativeLuminance(background));
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static double RelativeLuminance(RgbColor color) =>
        (0.2126 * Linearize(color.Red))
        + (0.7152 * Linearize(color.Green))
        + (0.0722 * Linearize(color.Blue));

    private static double Linearize(byte channel)
    {
        double value = channel / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "InputTracker.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Unable to locate InputTracker.sln from the test output directory.");
    }

    private readonly record struct RgbColor(byte Red, byte Green, byte Blue);
}
