# InputTracker 可交互项源码核对

## 结论与范围

截至 2026-10-02，已只读核对 `src/InputTracker.App` 下 5 个 XAML 和 6 个 C# code-behind / 控制器文件：`App.xaml`、`App.xaml.cs`、`MainWindow.xaml`、`MainWindow.xaml.cs`、`ConsentWindow.xaml(.cs)`、`GamepadConfirmationWindow.xaml(.cs)`、`DateRangePicker.xaml(.cs)`、`TrayIconController.cs`。下表按 **40 个逻辑交互组**列出；动态模板中的日历格、设备选项和热力图格按一组说明，不把每个重复生成项误算成独立实现。

这是源码审查，不是运行时点测。鼠标命中、焦点顺序、Esc/Enter、系统原生对话框、Windows 托盘重开和真实设备变化均未实测。各控件若没有明确应用事件，下面只标注 WPF/Win32 默认行为或“待现场验证”，不视为已验收。第 12 张交互状态板展示的是拟议的 hover/focus/disabled 视觉规范，不代表现有 ControlTemplate 已实现这些状态。

## 交互清单

| ID | 页面 / 控件 | 触发与当前行为 | 允许、禁用与键盘/取消语义 | 可见反馈、示意图覆盖与源码证据 |
|---|---|---|---|---|
| I01 | 自定义窗口标题栏：退出、最小化、最大化/还原、关闭 | “退出”发起显式退出；最小化进入最小化状态并隐藏到托盘；最大化切换最大化/普通；关闭调用 `Close()`，通常被关闭策略拦截并隐藏到托盘。标题栏留有 WindowChrome 拖动与 resize 边界。 | 没有应用级 IsEnabled 条件；最大化 ToolTip 随状态变“最大化/还原”。自定义按钮支持通用 Button 键盘焦点/按键触发，但此三按钮样式没有 IsKeyboardFocused 提示；标题栏拖动/resize 由 WindowChrome 提供，无应用 KeyDown。关闭能否真正退出取决于退出策略。 | 01–07/11 有主窗静态图；12 展示拟议的标题栏 hover/focus 样式，不代表源模板已有 focus 提示。实现：MainWindow.xaml:1-24,593-618；MainWindow.xaml.cs:163-197；App.xaml.cs:139-145。 |
| I02 | 全局“暂停采集”/“恢复采集” | 调用 CollectionController 暂停/恢复；异常交给全局采集状态处理。 | 依 `snapshot.CanPause/CanResume` 同时控制 Enabled 与 Visible；另一动作隐藏。离线恢复准备中两个都禁用。无显式快捷键。 | 01–07/11 展示部分全局状态/按钮，不含禁用条件转换。MainWindow.xaml:629-667；MainWindow.xaml.cs:112-155,158-162。 |
| I03 | 左侧 Tab 导航（总览、键盘热力图、鼠标按键、手柄统计、数据工具、设置、隐私） | 选择 TabItem 切页；仅 Overview/KeyboardHeatmap/MouseButtons/DataTools 页面显示上方范围筛选。 | 7 项均没有代码设置 IsEnabled；TabControl 自带键盘导航，模板在 TabControl 内设 `KeyboardNavigation.TabNavigation=Local`。未设置应用级 KeyDown。TabItem 模板有 hover/selected/disabled，未定义 focus/pressed 状态。 | 01–07 覆盖 7 个页面静态图；12 展示拟议 Tab focus 样式，但不是当前实现。MainWindow.xaml:389-494,699-704,776,875,1087,1278,1361,1422；MainWindow.xaml.cs:313-320。 |
| I04 | 共享日期范围入口 `ViewDateRangePicker` | 点击范围按钮打开日期 Popup；确定后 `RangeChanged` 刷新统计。用于总览、键盘、鼠标及 CSV 导出的查看范围。 | 离线恢复前 `ViewRangeControls.IsEnabled=false`；非范围页面整条控件隐藏。无应用快捷键。 | 01/02/03/05/09 展示。09 是静态选择态，尚未展示焦点/打开/关闭操作。MainWindow.xaml:678-694；MainWindow.xaml.cs:112-123,308-311。 |
| I05 | 日期预设：今天、7 天、14 天、30 天 | 按钮以今天为结束日，设置包含首尾的对应天数，更新待提交选择。 | 不单独禁用；日期控件整体禁用时跟随父级。按钮继承 Popup 按钮样式，可鼠标点击和 WPF 键盘触发；没有明确默认按钮。 | 修订后的 09 已正确将“7 天”设为选中，和 2026/09/26–2026/10/02 这段首尾均计入的七天范围一致。DateRangePicker.xaml:127-140；DateRangePicker.xaml.cs:129-137。 |
| I06 | 月份前进/后退 | `‹` 始终回退一个月；`›` 仅当下一月不晚于最大日期所在月时前进。 | 前进按钮按月边界禁用；后退按钮源码中没有历史下限。无明确按键事件，按钮继承普通 WPF Button 输入。 | 修订后的 09 已将 2026/10 的 `›` 画成禁用。DateRangePicker.xaml:178-185；DateRangePicker.xaml.cs:148-163,183-195。 |
| I07 | 月历 42 个日期格 | 第一次选中日期设为范围起点和暂定终点；第二次选中后按先后顺序归一成起止日期；点击邻月日期会切到该月。 | 今天之后 `IsEnabled=false`；不在当前月的日期仍可选，只降低不透明度。无专用 KeyDown；单元格是 Button，可通过 WPF 默认焦点/按键操作，但焦点样式缺失。 | 修订后的 09 使用从 2026/09/27 开始的 6 行网格，显示 9/27–10/2 被选中、10/2 为可见端点，开始卡仍显示 9/26；10/3 及后续日期禁用。12 展示拟议的日期焦点/禁用态，不代表当前 Button 模板实现。DateRangePicker.xaml:196-209；DateRangePicker.xaml.cs:34-77,139-146。 |
| I08 | 日期 Popup 的取消、确定、外部点击与 Esc/Enter | “取消”丢弃 `_pending` 并关 Popup；“确定”提交起止日期、关闭并在发生变化时发 RangeChanged；Popup `StaysOpen=False`，外部点击会关闭，下一次打开会从已提交值重建待选状态。 | `取消`和`确定`均未设 `IsCancel`/`IsDefault`；Popup/控件没有 KeyDown、Closed、Esc 处理器。外部点击的最终表现可由 WPF Popup 运行时决定。Esc 是否关闭、关闭后焦点落点及 Enter 是否触发当前焦点按钮均未实测。 | 09 保留现有“取消/确定”，没有单独显示外部点击关闭；图中不增加源码不存在的 X。DateRangePicker.xaml:116-118,214-226；DateRangePicker.xaml.cs:165-180。 |
| I09 | “刷新” | 立即请求一次 Dashboard 刷新，更新时间/错误写在范围栏和页面统计区域。 | 常规 Enabled；离线恢复准备时禁用；页面隐藏时后台定时器停止，重显后刷新并启动 2 秒定时器。没有防重点击禁用，刷新并发以 pending 合并。 | 01/02/03/05 有按钮静态图；11 有错误状态条示例。MainWindow.xaml:681-692；MainWindow.xaml.cs:831-848,934-1018。 |
| I10 | 键盘设备下拉 `KeyboardDeviceSelector` | 选择设备后更新别名编辑器并刷新所选键盘统计/热力图。 | 默认可用；离线恢复准备中禁用；无设备时可为空。无自定义 SelectionChanged 限制；使用应用自绘 ComboBox。 | 02 展示设备选择静态态；09 的键盘选择只是重命名局部示意。MainWindow.xaml:796-798；MainWindow.xaml.cs:850-868,969-975。 |
| I11 | 键盘“重命名设备”Expander、`KeyboardAliasInput`、保存、清除 | Expander 显示/隐藏编辑器；文本最多 128 字；“保存”保存别名；“清除”清除别名但保留已有统计。反馈写在 `KeyboardAliasStatusText`。 | 无设备或别名变更中时文本框和保存/清除禁用；清除仅已有别名时可用；离线恢复时全部禁用。未挂 TextChanged/LostFocus；输入只在保存按钮点击时写入。Expander 无 Expanded/Collapsed 应用事件，沿用 WPF 键盘行为。Enter/Esc 没有应用级提交/清空语义。 | 09 展示展开控件；12 展示通用输入 focus/disabled 与 Expander focus 候选状态，不等于应用实际绑定条件。helper 当前文案在 09 中存在文字差异。MainWindow.xaml:799-817；MainWindow.xaml.cs:858-860,882-888,898-932,1036-1067。 |
| I12 | 键盘热力图键位格/“其他按键” | 键位格是 Border/DataTemplate，不是按钮，无点击操作；悬停显示 AccessibleLabel ToolTip。 | 不存在 Enabled 条件或键盘动作；Tab 不会把普通 Border 当作按钮导航。 | 02 覆盖热力图静态图；键位 hover ToolTip 未单独示意。MainWindow.xaml:496-532,845-869。 |
| I13 | 鼠标设备下拉 `MouseDeviceSelector` | 选择鼠标后清空旧计数并刷新当前范围计数，状态先显示正在更新。 | 默认可用；离线恢复准备时禁用；无设备可为空。 | 03 展示未选择设备，09 有选择器局部示意。MainWindow.xaml:896-898；MainWindow.xaml.cs:861-868,969-975,989-998。 |
| I14 | 鼠标“重命名设备”Expander、`MouseAliasInput`、保存、清除 | 与键盘别名编辑共享保存逻辑；只影响显示名，清除后记录仍在。 | 启用条件同 I11。没有 TextChanged/LostFocus 和应用级 Enter/Esc 处理。 | 09 局部控件可映射；12 展示通用输入焦点/禁用候选，但没有具体设备状态，且不表示现有样式已实现。MainWindow.xaml:899-917；MainWindow.xaml.cs:861-862,890-896,898-932,1036-1067。 |
| I15 | 鼠标图与左右/中/X1/X2 计数 | 这是图形和只读计数，不是可点击鼠标按钮。 | 无点击处理、禁用条件或焦点导航。 | 03 覆盖静态图；没有 hover/点击提示。MainWindow.xaml:920-1086。 |
| I16 | 手柄设备下拉 `GamepadDeviceSelector` | 探测后从连接设备中选取；设备显示匿名序号，保留已记住设备或回退首个设备。选择后更新状态、校准配置和热图。 | 仅获得手柄单独授权且不在校准中时可用；初次未授权时禁用；设备检测/读取能力也未就绪时不可选。 | 04 有手柄页面状态；08 对话框板不代替设备下拉；09 只示意键盘下拉。MainWindow.xaml:1102-1104；MainWindow.xaml.cs:60,675-706,683。 |
| I17 | 手柄品牌、布局下拉 `GamepadBrandSelector` / `GamepadLayoutSelector` | 品牌选项为“Xbox”“其他品牌 / 第三方”；布局只有“Xbox 布局”；变化刷新手柄控件。 | `_capture` 未就绪时禁用；品牌和布局在手柄授权前仍可选。必须先选两者才能检测设备。 | 04 展示静态下拉，但无展开选项态。MainWindow.xaml:1112-1117；MainWindow.xaml.cs:52-64,523-526,535-538,681-685。 |
| I18 | “检测设备” | 未授权时先弹“手柄采集说明”；同意后保存独立授权、开启手柄读取，并提示按任意键使设备出现。异常反馈在 `GamepadStatusText`。 | `_capture` 可用且品牌/布局已选择时可用；否则禁用。拒绝授权不开始检测。 | 08 展示授权窗口；04 展示手柄主页面；未展示检测中/设备未出现错误态。MainWindow.xaml:1105-1107；MainWindow.xaml.cs:532-563,684-685。 |
| I19 | “检查按键”及校准确认 | 未校准时先确认开始；校准时确认当前候选或扳机松开点；所有项识别后弹“确认保存手柄校准”，保存后才统计。运行异常写入状态文本。 | 已授权且选中设备时可用；校准中按钮文字按状态变为“校准中”“确认此键”“确认扳机松开值”“确认并保存”。无设备/未授权时禁用。 | 08 覆盖四种确认窗口；04 可映射主板；12 展示通用按钮焦点/禁用态候选，但没有串起本页校准流程。MainWindow.xaml:1262-1265；MainWindow.xaml.cs:565-621,686,723-735。 |
| I20 | “此键不支持”/“重新操作” | 没有候选时跳过当前映射；已有候选时重试同一目标。按钮文案由 `HasGamepadCalibrationCandidate` 切换。 | 仅在已授权、正在校准且有当前目标时启用。 | 04 主板若未展示两种标签则需补充；08 的窗口不覆盖此页内操作。MainWindow.xaml:1268-1270；MainWindow.xaml.cs:623-630,687-689。 |
| I21 | 手柄统计启用/停用 | 初次启用要求已保存至少一个映射，弹窗再次确认具体设备与品牌；停用时立即操作、不再弹窗。按钮文案为“启用统计/停用统计”。 | 需要授权、选中设备、非校准态且已有映射或当前已启用；无配置时禁用。更改失败时回滚配置并显示错误。 | 08 覆盖启用确认；04 主板显示静态状态。缺少按钮启用/停用两态与设备名变化。MainWindow.xaml:1266-1267；MainWindow.xaml.cs:632-673,690-694,720-722。 |
| I22 | 手柄布局热图与常用键 | 图中位置点、常用键卡片均为 ItemsControl 中的 Grid/Border，不是按钮；悬停显示 AccessibleLabel ToolTip。 | 不可点击、没有键盘焦点；支持/未知/不支持靠描边、虚线和透明度区分。 | 04 覆盖静态热图；12 展示通用 Tooltip 候选样式，但没有每个手柄位置提示或校准候选状态放大图。MainWindow.xaml:534-578,1149-1161,1204-1238。 |
| I23 | “导出 CSV + PNG” | 使用当前查看范围内的键盘统计，输出后在数据操作状态区显示 CSV 和 PNG 路径。没有 SaveFileDialog。 | `_dataTools` 不可用或当前键盘范围结果不存在时显示提示；通用数据操作进行中/离线恢复中禁用。 | 05/10 为数据工具静态板；09/10 不展示导出文件名选择器，因为源码没有此选择器。MainWindow.xaml:1288-1290；MainWindow.xaml.cs:263-277,505-516。 |
| I24 | “创建完整备份” | 调用备份操作，成功后显示路径和文件数；异常显示统一失败状态。 | `_dataTools` 不可用、数据操作进行中、离线恢复中禁用。没有应用文件选择框。备份安全边界由服务实现；源码按钮没有独立二次确认。 | 05/10 展示数据工具/备份概念，未展示操作中与完成路径反馈。MainWindow.xaml:1291-1292；MainWindow.xaml.cs:279-286,485-516。 |
| I25 | “恢复本地备份” + 原生 OpenFileDialog + 原生最终确认 | 点按钮后先锁住数据工具控件，调用系统 OpenFileDialog，标题“选择程序目录内的 InputTracker 恢复备份”，只选一个 `.itbackup`；验证后弹 Windows 警告 MessageBox。选择器取消不执行；最终确认默认 No，取消仅恢复操作 UI；确认后离线停止与恢复，成功/失败均退出。 | `_dataTools` 不可用、已有数据操作中、恢复中禁用。系统选择器由 Windows 管理，Esc/取消按原生行为；MessageBox Yes/No 默认 No，标准 Escape/Enter 结果受 Win32 对话框默认键盘语义影响，未实测。 | 10 展示原生选择器、确认和结果状态；选择框仍是图稿示意，不代表现场像素。MainWindow.xaml:1293-1294；MainWindow.xaml.cs:431-483；AppOfflineRestoreCoordinator.cs:82-163。 |
| I26 | “删除记录”Expander | 展开/收起删除表单，不执行删除。 | 初始折叠；数据工具控件受恢复/忙碌状态统一禁用，但 XAML 未单独给 Expander IsEnabled。使用 WPF 默认键盘行为，无 Expanded/Collapsed handler。 | 05 有数据工具页静态板；未展示展开前/后和忙碌禁用。MainWindow.xaml:1298-1346；MainWindow.xaml.cs:505-516。 |
| I27 | 删除内容下拉 `DeletionKindSelector` | 选键盘、鼠标、手柄或键盘和鼠标；SelectionChanged 显示相应设备选择器；初始选中键盘。 | `_dataTools` 不可用、工具忙、离线恢复时禁用。 | 05 有表单静态图；10 有确认弹窗；缺选项展开和切换状态。MainWindow.xaml:1305-1311；MainWindow.xaml.cs:63-64,291-306,505-516。 |
| I28 | 键盘/鼠标/手柄删除设备下拉 | 选具体设备；“全部”时同时要求一个键盘和一个鼠标；刷新后各列表保留原选择，否则首选一个有效设备。 | `_dataTools` 不可用/忙/恢复时禁用；没有设备时可能为空，点击执行会报“请先选择一个…”。 | 05 有控件示意；未展示“全部”同时选两个设备。MainWindow.xaml:1316-1335；MainWindow.xaml.cs:343-345,390-397,965-975,505-516。 |
| I29 | 删除日期范围 `DeletionDateRangePicker` | 与共享日期组件同一行为，但独立值，不改变顶部查看范围。 | 数据工具进行中/离线恢复时随 `DeletionDateControls` 禁用。外观复用 I04–I08 的 popup。 | 05/09 覆盖单个日期弹层外观；09 未专门标明删除日期与查看范围是两份独立值。MainWindow.xaml:1336-1341；MainWindow.xaml.cs:332-339,505-516。 |
| I30 | “查看并删除所选记录”预览与 MessageBox | 检查设备/范围/安全暂停状态并先预览计数；不可执行只显示状态；可执行时弹批量或单设备 Windows 警告确认。确认默认 No；取消显示“已取消删除，没有改动数据。”；确认才执行，结果含删除数和备份路径。 | `_dataTools` 不可用/忙/恢复时禁用；“全部”必须分别选键盘和鼠标；非法或空范围给状态提示。没有 app 自制确认框。 | 10 覆盖永久删除/备份确认，但应确保设备、日期、数量、默认否和两类批量语义清楚。05 有表单静态态。MainWindow.xaml:1342-1343；MainWindow.xaml.cs:323-429；DataTools 控件锁定：505-516。 |
| I31 | 主题“浅色/深色” | 应用 UiTheme 资源并更新 ThemeStatusText。 | 没有动态禁用条件；选中态由初始按钮样式与主题状态文字提示，没有代码保存/恢复所选态。 | 06 展示主题静态面；12 展示通用按钮 focus 候选，不代表主题切换按钮当前实现了此状态。MainWindow.xaml:1374-1383；MainWindow.xaml.cs:216-226。 |
| I32 | 开机启动“启用/关闭” | 调用 StartupShortcutManager，成功刷新状态；异常显示“开机启动设置失败…”或查询错误。 | XAML 无 IsEnabled 绑定；若 `_startup` 为 null，点击处理器直接 return，界面虽显示“当前无法设置开机启动”仍保持按钮可用，这是可见行为与反馈缺口。 | 06 展示设置页静态图，未体现管理器缺失态/失败反馈。MainWindow.xaml:1393-1402；MainWindow.xaml.cs:212-214,228-260。 |
| I33 | 隐私页与数据位置 | 文字展示全局记录状态、数据保存位置和退出/卸载说明；页内没有额外按钮或链接。 | 通过 I03 切页和 I34 滚动浏览；并非可交互链接。 | 07 覆盖隐私内容；11 有若干全局状态样例。MainWindow.xaml:1422-1444；MainWindow.xaml.cs:146-155。 |
| I34 | 页面与下拉列表滚动条 | 7 个页面 ScrollViewer（总览、键盘、鼠标、手柄、数据工具、设置、隐私）为纵向 Auto；自绘 ComboBox 下拉另有 CanContentScroll 的 ScrollViewer。 | 鼠标滚轮/拖动滚动条及标准键盘导航由 WPF 提供，没有应用 Scroll/KeyDown 事件或自定义滚动反馈。实际窗口最小 900×560；不同 DPI/字体下溢出与滚动条可见情况未实测。 | 11 展示 900×560 小窗滚动示意；12 展示拟议滚动条静止/hover 和 Tab/Shift+Tab 说明，不能据此认定源码控件模板已实现。MainWindow.xaml:8,224-226,704,777,876,1088,1279,1362,1423。 |
| I35 | 首次启动 `ConsentWindow` | 通过“同意并开始记录”返回 true；“暂不开始”和右上 X 返回 false，由 first-run consent 逻辑决定是否继续启动记录。 | “暂不开始”设 `IsCancel=True`，Esc 取消；右上 X 有 Later click。没有 `IsDefault`；Enter 没有显式绑定“同意”。Button 通用样式有 hover/pressed/focus，但不定义 disabled 外观。 | 修订后的 08 保留一个右上关闭 X，移除了最大化/最小化；符合 `ResizeMode=NoResize`。08/12 有静态或候选状态示意。ConsentWindow.xaml:5-19,78-87,110-115；ConsentWindow.xaml.cs:7-11；PortableSettings.cs:153-168。 |
| I36 | 手柄确认模态窗（授权/开始校准/保存校准/启用统计） | 同一 `GamepadConfirmationWindow` 按构造参数显示四组标题、披露和按钮；Cancel 返回 false，Confirm 返回 true；右上 X 为 IsCancel。 | 窗口 `ResizeMode=NoResize`；Esc 经 `IsCancel` 应取消；无 `IsDefault`，Enter 未显式绑定确认。键盘 Button 有 focus/hover/pressed 视觉，无 disabled trigger。 | 修订后的 08 保留每个窗的关闭 X，移除了所有最大化/最小化；符合 `ResizeMode=NoResize`。08/12 有确认窗和候选按钮态示意。GamepadConfirmationWindow.xaml:5-18,79-104；.cs:7-18；调用：MainWindow.xaml.cs:545-550,595-610,646-650。 |
| I37 | 托盘图标、右键菜单、双击、状态 ToolTip | 右键菜单为“打开 InputTracker / 暂停 / 恢复 / 退出”；双击图标打开主窗；暂停/恢复调用采集控制；退出在菜单关闭后延后退出，若退出被拒则恢复托盘图标。系统 Tooltip 随记录状态显示。 | “打开”受退出阶段控制；暂停/恢复分别按 `CanPause`/`CanResume` 禁用。菜单弹出/关闭由 `ContextMenuStrip` 事件跟踪。没有 balloon/toast。鼠标由 WinForms/Windows 原生语义，无应用快捷键。 | 09 展示原生菜单一静态状态（暂停禁用）；需提示随采集状态切换。TrayIconController.cs:31-66,85-149；退出序列：152-211。 |
| I38 | 单实例启动提示 | 次实例弹原生信息 MessageBox：“InputTracker 已在运行。请从任务栏托盘打开现有实例。”点击确定后退出码 2。 | 仅交互启动时显示，self-check/hold-smoke 不弹窗。MessageBox 默认系统按钮和 Enter/Esc 语义，未实测。 | 09 有原生信息提示静态板。App.xaml.cs:32-49。 |
| I39 | Tooltip / 自动化标签 | 可 hover/辅助技术读取：标题最小化、最大化/还原、关闭、Consent 暂不开始、Gamepad 关闭确认、键盘键位格 AccessibleLabel、手柄 heatmap/highlight AccessibleLabel。 | ToolTip 由 WPF 延迟显示和窗口边界决定；均无自定义事件。 | 12 展示按键悬浮提示候选样式；具体每个 ToolTip 仍来自绑定并须运行时核对。MainWindow.xaml:500,535-536,605,609-614,1211-1215；MainWindow.xaml.cs:197；ConsentWindow.xaml:81-84；GamepadConfirmationWindow.xaml:82-85。 |
| I40 | 全局状态、数据操作状态及异常反馈 | 状态栏/状态文字显示开始、暂停、异常、设备未校准、导出/备份/删除/恢复进度与结果；它们是只读文本，不是按钮。 | 恢复进行时多数操作控件禁用；状态不确定必须继续按“不确定”表达，不应标成已停止。没有错误弹窗事件（除明确删除/恢复确认和单实例提示）。 | 10/11 展示部分状态；生成图的实际状态和服务时序未点测。MainWindow.xaml.cs:104-142,146-156,485-516,934-1018；PrivacyDisclosure.cs:8-29；AppOfflineRestoreCoordinator.cs:82-163。 |

## 事件覆盖核对

- XAML 的 Click 事件、MainWindow 构造函数里的 4 个 Gamepad Button Click 订阅、3 个 Gamepad ComboBox SelectionChanged 订阅、DeletionKindSelector、主导航和 DateRangePicker `RangeChanged` 均已映射到 I01–I40。事件位置：MainWindow.xaml.cs:56-64；各 XAML 行号见表。
- `TextChanged`、`LostFocus`、`KeyDown`、`Expanded`、`Collapsed` 在本次审查文件中没有应用事件订阅；TextBox 只有读取 `Text` 后由 Save/Clear 按钮提交。`StateChanged`、`Closing`、`Loaded`、`Closed`、可见性事件和托盘菜单 Opened/Closed 已映射到 I01/I34/I37。
- 普通 WPF Button/ComboBox/TabControl/Expander 与原生 Windows MessageBox/OpenFileDialog 的默认键盘行为没有在运行中的应用上验证。不要把控件模板源码推导替代 Esc/Enter/Tab 顺序的现场验收。

## 主题控件状态审查与当前差异

- 主窗普通 Button 模板定义 hover、不透明度按下、键盘焦点边框和 disabled 不透明度；但 CaptionButtonStyle 只有 hover/pressed，没有键盘焦点或 disabled 专属状态：MainWindow.xaml:46-90,111-136。
- ComboBox 自绘模板定义 hover/下拉打开边框、disabled 整体不透明度；ComboBoxItem 定义高亮/已选，没有键盘焦点样式。ComboBox 的内部 ToggleButton `Focusable=False`，模板也没有 IsKeyboardFocusWithin 提示：MainWindow.xaml:149-238,240-266。
- Expander 模板有展开箭头、hover、键盘焦点边框和 disabled；导航 Tab 模板有 hover、selected、disabled，没有独立键盘焦点/pressed 状态：MainWindow.xaml:303-387,389-448。
- 日期通用按钮有 hover、pressed、disabled；月历格继承这些状态且另有范围/端点/今天/异月显示。该按钮模板没有显式键盘焦点状态：DateRangePicker.xaml:11-79。
- Consent 与 Gamepad 确认按钮定义 hover/pressed/focus，但没有 disabled trigger；Caption/关闭钮沿用相同样式：ConsentWindow.xaml:21-61；GamepadConfirmationWindow.xaml:20-60。
- TextBox 未自定义 ControlTemplate，仍用 WPF 默认模板；源码没有专门 hover/focus/disabled 展示。这不等于不存在系统默认行为。
- 当前 App.xaml 实际颜色资源是浅色 #F4F6FB/#087C85、深色 #0A0F1C/#F8FAFC；新设计板按用户确认的青绿方向拟定 #F4F8F7/#087F75、#101C1A/#5BD0B5。图稿是拟议主题，不是当前实际色值；实施文字对比修正另见 design-notes.md。App.xaml:7-25。

## 随图说明与后续候选（最多 8 项）

1. **08 授权与校准窗（已修正）**：四个确认窗已移除最小化/最大化图标，仅保留关闭/取消；与源码 `ResizeMode=NoResize` 和取消语义一致。
2. **09 日期选择器（已修正）**：当前日期卡为 2026/09/26–2026/10/02，共 7 个包含首尾的日子；已高亮“7 天”，月历正确显示 9/27–10/2 选中，10/2 为端点，10/3 及之后禁用，下一月 `›` 禁用。图中没有新增右上 X；当前取消按钮与外点关闭语义保持源码映射。
3. **焦点态说明/局部图**：12 已提供按钮、标题栏、下拉、导航、输入、日历、滚动等拟议焦点/状态示意；这是待实现的视觉规范，当前源码 ControlTemplate 的状态差异仍以“主题控件状态审查”一节为准。
4. **禁用态补例**：设备未选时键盘/鼠标重命名控件、无别名时清除、未授权/无设备时手柄操作、未校准时启用统计、数据工具忙碌时、托盘暂停/恢复反向禁用。
5. **键盘操作说明**：注明确认窗 Esc 会取消、无显式 Enter 默认确认；日期 Popup 没有应用级 Esc/Enter 处理器，外点关闭行为需现场验证。避免图示让用户认为点击任意空白会应用日期。
6. **数据工具路径**：明确顶部查看范围与删除专用日期范围互相独立；“全部”需要各选一个键盘与鼠标；导出没有 SaveFileDialog，恢复使用系统 OpenFileDialog。
7. **标题栏/托盘行为**：关闭和最小化会隐藏到托盘，标题栏“退出”才走显式退出；托盘右键菜单中的暂停/恢复可用性随全局采集状态变化。
8. **开机启动无管理器状态**：当前状态可提示“无法设置”，但按钮仍可点击且 handler 静默返回；批准后可将按钮禁用并说明原因，或提供明确反馈，不要伪造成功状态。

## 验收边界

源码已核对上述 40 组的声明、代码处理器、启用/禁用和可见反馈。未启动 App、未触碰设备、未实点鼠标/键盘/托盘/系统对话框、未验证分辨率和 DPI。源码交互组 **40/40 已映射，运行时点测 0 项**。后续现场至少按 I01、I04–I08、I11、I16–I21、I25–I30、I32、I35–I38 的危险边界、取消和焦点路径验证。
