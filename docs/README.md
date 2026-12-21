# 文档导航

项目状态、从全新克隆构建和运行自动测试见[仓库 README](../README.md)。以下文档按用途查找；`docs/history/` 只记录历史，不作为当前产品契约。

## 使用与实现

- [源码分层与数据流](architecture/README.md)
- [更新记录](../CHANGELOG.md)

- [绿色版使用、数据位置与卸载](user-guide/README.md)
- [输入设备身份与隐私边界](input/device-identity-v1.md)
- Storage：[写入、设备身份与手柄物理按键配置](storage/storage-service-v1.md)、[查询](storage/storage-query-v1.md)、[导出、备份、恢复与删除](storage/export-backup-delete-v2.md)、[App 离线恢复流程](storage/offline-restore-app-design.md)
- 手柄真实硬件验收步骤见[输入硬件与性能](../tests/Acceptance/Manual/input-core-hardware-runbook.md)；按 HID 布局识别兼容手柄，统一按 Xbox 物理位置显示，识别有误时可单独校准。

## 验收

- [分阶段验收计划](development/acceptance-plan.md)
- 人工现场清单：[Bootstrap](../tests/Acceptance/Manual/bootstrap-checklist.md)、[输入硬件与性能](../tests/Acceptance/Manual/input-core-hardware-runbook.md)、[Storage](../tests/Acceptance/Manual/storage-checklist.md)、[Portable](../tests/Acceptance/Manual/portable-checklist.md)、[离线恢复](../tests/Acceptance/Manual/offline-restore-checklist.md)

人工清单与相应的证据 schema 保留在 `tests/Acceptance/Manual/`，验收代码和脚本直接检查这些路径。

## 历史记录

- [Storage 耐久性实验](history/storage-durability-spike.md)：已退役鼠标轨迹方案的实验记录，不能代替现行 Storage 契约。
- [本地测试包历史](history/local-test-package-history.md)：已交付测试包的来源、反馈与历史清理记录。

## 本地运行目录

当前便携版只使用 `artifacts/InputTracker/`。该位置由 Git 忽略，包含用户数据库和设置。升级、迁移或清理前先退出程序并校验备份。运行数据不得纳入公开提交。历史测试包记录已移入[交付记录](history/local-test-package-history.md)。
