# InputTracker

Windows 10/11 x64 本地绿色版输入统计工具（开发中）。程序按设备采集键盘统计和鼠标按键次数，不保存输入文字、窗口信息、鼠标移动位置或路线。采集需首次明确同意，可随时暂停；数据、配置和备份保存在程序目录内。

设备菜单中绿点表示在线，灰点表示离线。选择具体设备后打开「重命名设备」，可以查看系统识别的名称，保存别名或重置命名。系统未提供有效名称时使用编号。详见[更新记录](CHANGELOG.md)。

手柄页选择“检测手柄”，授权后按一下按键唤醒设备。识别成功即可启用统计。旧版已开启统计的手柄需点“开启摇杆与扳机”。在热力图右上角选择具体手柄可改名，断开连接后仍可从历史列表选择。未识别的布局可在“高级设置”校准，LT、RT 也可单独校准。

摇杆每次推出再回中计一次，按偏移最大处归入八个方向之一。L3、R3 按下次数单独统计。共享轴无法准确还原两个扳机同时按下的情况。只保存每日汇总，不保存摇杆轨迹。

当前代码提供日期范围查看、完整统计日范围删除、备份与离线恢复。删除前会创建备份；日内部分范围不支持。Storage 阶段自动验收覆盖了上述删除边界，但真实硬件、系统生命周期和恢复操作仍未完成最终现场验收，因此当前版本不应视为正式发布版。

## 从全新克隆构建

在 Windows PowerShell 中，先用 [Microsoft 的 .NET 安装脚本](https://learn.microsoft.com/dotnet/core/tools/dotnet-install-script)将 .NET 10 SDK 安装到仓库本地的 `.tools/dotnet`：

```powershell
New-Item -ItemType Directory -Force .tools | Out-Null
Invoke-WebRequest -Uri https://dot.net/v1/dotnet-install.ps1 -OutFile .tools/dotnet-install.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .tools/dotnet-install.ps1 -Channel 10.0 -InstallDir .tools/dotnet
```

然后构建并运行自动测试：

```powershell
& .\.tools\dotnet\dotnet.exe restore InputTracker.sln
& .\.tools\dotnet\dotnet.exe build InputTracker.sln -c Release --no-restore
& .\.tools\dotnet\dotnet.exe test InputTracker.sln -c Release --no-build
& .\.tools\dotnet\dotnet.exe publish src\InputTracker.App\InputTracker.App.csproj -c Release -r win-x64 --self-contained true --no-restore
```

分阶段验收运行 `powershell -ExecutionPolicy Bypass -File scripts/verify.ps1 -Stage Portable`。自动测试不能替代真实键盘、鼠标和 Windows 会话现场验收。

## 本地运行与更新

日常使用固定入口 `artifacts/InputTracker/InputTracker.exe`。开发构建在 `.tools/build/` 下，直接启动开发副本会创建另一套独立数据。请勿将程序运行目录作为可随意清空的缓存。

发布更新前请退出托盘程序，备份整个运行目录，将新版本先发布到空目录，核验后只更新程序文件。保留 `data/`、`backups/` 和 `InputTracker.settings.json`。数据库升级后如需回退，先另存升级后的记录，再配套还原旧程序与旧库。

## 文档入口

[文档导航](docs/README.md)区分使用说明、现行实现契约、验收材料和历史记录，另见[代码导航](docs/architecture/README.md)和[绿色版说明](docs/user-guide/README.md)。`.tools/` 是被 Git 忽略的本地工作目录，不属于源码版本。
