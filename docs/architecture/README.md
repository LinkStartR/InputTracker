# 代码导航

应用由三个项目组成，项目文件和解决方案入口保持稳定。下表列出常见改动的起点。

| 任务 | 入口 |
|---|---|
| 启动、托盘、暂停和退出 | [App.xaml.cs](../../src/InputTracker.App/App.xaml.cs)、[Windows 集成](../../src/InputTracker.App/Services/Windows/) |
| 统计页与选择器 | [页面](../../src/InputTracker.App/Views/)、[可复用控件](../../src/InputTracker.App/Controls/)、[主题](../../src/InputTracker.App/Themes/) |
| 日期范围和统计展示 | [视图模型](../../src/InputTracker.App/ViewModels/)、[展示模型](../../src/InputTracker.App/Models/) |
| 采集控制和手柄识别 | [采集](../../src/InputTracker.App/Services/Capture/)、[手柄](../../src/InputTracker.App/Services/Gamepad/) |
| 系统消息与设备名称 | [输入管线](../../src/InputTracker.Input/)、[Windows 设备接口](../../src/InputTracker.Input/Win32/) |
| 数据库、迁移和恢复 | [应用存储协调](../../src/InputTracker.App/Services/Storage/)、[持久化](../../src/InputTracker.Storage/) |

## 数据流

Windows 输入消息进入有界队列。输入工作线程解析设备信息，存储层按身份指纹关联设备。设备名只用于显示，系统名称和用户别名分别保存。统计页按设备 ID 和日期查询，离线时也保留历史。修改任一层后运行[对应测试](../../tests/)及[验收计划](../development/acceptance-plan.md)中的相关检查。

## 维护约定

页面独有逻辑与页面放在一起，共享交互放在 Controls。更改存储格式时新增迁移并验证旧库副本，保留历史迁移的校验值。旧设计稿位于 [design](../design/)，历史验证记录位于 [history](../history/)。
