# 文档导航

项目状态、从全新克隆构建和运行自动测试见[仓库 README](../README.md)。以下文档按用途查找；`docs/history/` 只记录历史，不作为当前产品契约。

## 使用与实现

- [绿色版使用、数据位置与卸载](portable/README.md)
- [输入设备身份与隐私边界](input/device-identity-v1.md)
- Storage：[写入、设备身份与手柄物理按键配置](storage/storage-service-v1.md)、[查询](storage/storage-query-v1.md)、[导出、备份、恢复与删除](storage/export-backup-delete-v2.md)、[App 离线恢复流程](storage/offline-restore-app-design.md)
- 手柄真实硬件验收步骤见[输入硬件与性能](../tests/Acceptance/Manual/input-core-hardware-runbook.md)；按 HID 布局识别兼容手柄，统一按 Xbox 物理位置显示，识别有误时可单独校准。

## 验收

- [分阶段验收计划](acceptance-plan.md)
- 人工现场清单：[Bootstrap](../tests/Acceptance/Manual/bootstrap-checklist.md)、[输入硬件与性能](../tests/Acceptance/Manual/input-core-hardware-runbook.md)、[Storage](../tests/Acceptance/Manual/storage-checklist.md)、[Portable](../tests/Acceptance/Manual/portable-checklist.md)、[离线恢复](../tests/Acceptance/Manual/offline-restore-checklist.md)

人工清单与相应的证据 schema 保留在 `tests/Acceptance/Manual/`，验收代码和脚本直接检查这些路径。

## 历史记录

- [Storage 耐久性实验](history/storage-durability-spike.md)：已退役鼠标轨迹方案的实验记录，不能代替现行 Storage 契约。
- [本地测试包历史](history/local-test-package-history.md)：已交付测试包的来源、反馈与历史清理记录。

## 本地手动测试包

`.tools/publish/` 保存供人工操作的自包含测试包，属于待验收候选包，不代表正式发布。每轮交付记录包名、对应 Git 提交、测试目的和反馈；历次交付见[本地测试包历史](history/local-test-package-history.md)。

新包准备好后，先检查旧包是否含有 `data/`、`backups/`、设置或其他运行数据，确定数据保留方式，再将不再需要的旧包移入回收站。不要把旧包的运行数据当作可重新构建的二进制清理，也不要把现有包直接用作破坏性验收的测试副本。自动验收生成的 `.tools/verification/` 快照是另一类证据，不计入人工测试包数量。

2026-12-20 当前待测包为 `.tools/publish/InputTracker-Resume-20261220/`，在 `f253a8943ae42666fb08ec184d3247cb5176c2cd` 基础上已本地更新手柄识别与命名、摇杆和扳机统计，数据库升级至 v8。日期范围的“近一年”从上年同日的次日算到今天，“全部”从当前库、当前时区最早的统计日算到今天。设备页默认合计全部键盘、鼠标或手柄，手柄统计范围独立于校准设备。界面优先使用本机安装的霞鹜文楷。真实锁屏和休眠仍待现场验证。

2026-10-17 当时待测包为 `.tools/publish/teal-ui-20261017-5904427/`，对应实现提交 `59044276b213dd3fdcb1c5496c2cbe6f8882348d`。本包补齐交互审查指出的四项状态缺口：标题栏按钮的禁用态、同意窗与手柄确认窗按钮的禁用态、主题选择按钮显示当前选中主题（此前只靠状态文字提示），以及导航 Tab 的按下反馈（`TabItem` 没有 `IsPressed` 模板属性，故用 `EventTrigger` + `Storyboard` 实现）。新包初始无 `data/`、`backups/` 或设置文件，共 484 个文件，与验收发布目录逐文件 SHA-256 一致，`--self-check` 退出码 0（以 `Start-Process -Wait` 实测）。Portable 自动验收共 520 项通过、0 失败、0 跳过（Acceptance 32、App 213、Input 53、Storage 222），54 个 gate 通过。真实硬件、锁屏/挂起、接收器重连以及完整多分辨率/DPI/主题视觉矩阵仍待现场验收；自动测试不代表硬件通过或正式发布。

2026-10-16 待测包为 `.tools/publish/teal-ui-20261016-9006802/`，对应实现提交 `90068020e4dc7497dc7bbbd8eff9fc8f4edce80d`。本包在青色界面刷新之上补齐设计稿要求的线稿细节：键帽加下侧倒角线、键盘机身加双层外框与前沿薄边、手柄画布中央补一个固定主题色的装饰键（仅外形展示，不参与统计、校准或热度）。新包初始无 `data/`、`backups/` 或设置文件，共 484 个文件，与验收发布目录逐文件 SHA-256 一致，`--self-check` 退出码 0（以 `Start-Process -Wait` 实测）。Portable 自动验收共 518 项通过、0 失败、0 跳过（Acceptance 32、App 211、Input 53、Storage 222），54 个 gate 通过。真实硬件、锁屏/挂起、接收器重连以及完整多分辨率/DPI/主题视觉矩阵仍待现场验收；自动测试不代表硬件通过或正式发布。

2026-10-15 待测包为 `.tools/publish/teal-ui-20261015-7f55d75/`，对应实现提交 `7f55d752579b64ef23e58b65bebab339ad9e68b8`。本包落地已批准的青色界面方向：浅色与深色两套调色板换为青绿主色，标题按钮、导航项、折叠头、输入框、下拉框和日期选择按钮统一可见的 2px 键盘焦点环，并在没有可用 Startup 文件夹时把开机启动按钮改为禁用并给出说明，不再保持可点击却无反馈。新包初始无 `data/`、`backups/` 或设置文件，共 484 个文件；Portable 自动验收共 517 项通过、0 失败、0 跳过（Acceptance 32、App 210、Input 53、Storage 222），54 个 gate 通过。真实硬件、锁屏/挂起、接收器重连以及完整多分辨率/DPI/主题视觉矩阵仍待现场验收；自动测试不代表硬件通过或正式发布。

2026-10-03 待测包为 `.tools/publish/gamepad-auto-20261003-5f86943/`，对应实现提交 `5f86943803cbf3c585135ecf905ada9c8bf85a8c`。本包增加 Xbox 手柄引导式自动校准，并按相同 Storage device GUID 记忆当前连接身份下的配置；首次仍需选择品牌和布局、按提示将每个控件按下并释放一次，普通按键自动前进，扳机先静置确认，共用 Z 轴且无法自动区分时需按提示手动校准，全部完成后才保存。检测与统计启用分开，停止后保持停止；不保证跨 USB、蓝牙、接收器或同型号手柄恢复配置。Portable 自动验收共 515 项通过、0 失败、0 跳过（Acceptance 32、App 208、Input 53、Storage 222），54 个 gate 通过；最终包 `--self-check` 退出码为 0，初始无 `data/`、`backups/` 或 `InputTracker.settings.json`，自检前后目录快照未变化。第三方 Xbox 布局 2.4GHz 实机逐键核对、共用 Z 轴扳机手动校准、锁屏/挂起、接收器重连及完整多分辨率/DPI/主题矩阵仍待现场验收；自动测试不代表硬件通过或正式发布。

2026-09-27 的只读盘点发现 12 个历史测试包，其中 8 个含 `data/`、8 个含设置文件；未发现 `backups/` 或日志。旧包按上述规则核对运行数据后再决定保留或清理；这些历史包的路径与反馈见[交付记录](history/local-test-package-history.md)。
