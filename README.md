# Modbus 上位机数据采集系统 (C# / WPF)

基于 **C# / WPF / .NET 8** 开发的工业级 Modbus 数据采集与监控上位机系统，支持 Modbus TCP/RTU 通信、实时与历史数据可视化、SQLite 历史存储、底层报文级调试与断线自动重连。

> 配套测试工具：
> - C# 报文抓取调试模块（内置 Stream 拦截、TCP 粘包解析、彩色 TX/RX 日志）
> - Python + PyQt5 Modbus TCP Slave 仿真器（支持正弦波/噪声/阶跃波形注入）
> - 仿真器测试工具网址：[https://](https://github.com/LGR486/PySlave)

## 📌 功能特性

- **Modbus TCP / RTU 双协议支持**：基于 `IModbusService` 接口抽象，UI 仅依赖接口，换协议无需修改界面；工厂模式按配置创建实例。
- **异步轮询采集**：`Task.Run` 后台线程轮询，不阻塞 UI；`Dispatcher` 跨线程更新界面，避免高频采集卡顿。
- **SQLite 历史数据存储**：
  - 参数化查询防 SQL 注入；
  - `lock` + 事务批量写入解决 `database is locked` 并发问题；
  - “变化才存 + 定时清理”控制数据量；
  - 浮点值 `Math.Round` 保留精度，避免 IEEE 754 尾数脏数据。
- **实时 / 历史曲线可视化**：基于 `LiveCharts2`，支持下拉框切换点位、实时滚动曲线与历史曲线回放，左右分栏布局，图表底部动态显示点位与模式。
- **底层报文调试**：通过 Stream 包装器拦截真实 TX/RX 报文，十六进制显示，TX/RX 颜色高亮；基于动态缓冲区 + Modbus 长度字段解决 TCP 粘包/半包。
- **断线重连与异常隔离**：连续失败 3 次触发自动重连（间隔 3 秒），重连期间轮询线程不退出；手动断开立即停止，不误触发重连。
- **彩色日志与自动贴底**：日志按 INFO/TX/RX/ERROR 着色，新日志自动滚到底部。

## 🛠️ 技术栈

- 语言：C# (.NET 8)
- UI：WPF + MVVM (`INotifyPropertyChanged`、`RelayCommand`)
- 通信：Modbus TCP/RTU（NModbus4 / System.IO.Ports）
- 图表：LiveCharts2 (SkiaSharp)
- 数据库：SQLite
- 配套：Python 3 + PyQt5 + pymodbus（仿真从站）

## 🏗️ 架构设计

采用 MVVM 分层：

- **Models**：设备配置、点位数据模型
- **Services**：Modbus 通信服务（`IModbusService` / TCP / RTU）、SQLite 数据库服务
- **ViewModels**：采集轮询、曲线数据、命令绑定、异常处理与日志
- **Views**：XAML 界面，仅负责展示与交互

### 通信解耦
抽象 `IModbusService`，TCP 与 RTU 两种实现通过 `ModbusFactory` 创建，ViewModel 不依赖具体协议类，方便测试与扩展。

### 线程安全
- 轮询使用 `Task.Run` + `CancellationToken`；
- 跨线程更新 UI 集合统一走 `Dispatcher.Invoke`；
- 数据库写入加 `lock` 并包事务；
- 使用 `_isManualDisconnect` 区分手动断开与异常掉线，避免重连竞争。

## 📷 运行截图

### 主界面（左右分栏：表格 + 实时曲线）
![主界面](screenshot_hmi.png)

### 底层报文调试（彩色 TX/RX）
![报文调试](screenshot_packet.png)

## 🚀 运行说明

1. 环境：Visual Studio 2022，.NET 8 SDK。
2. 启动一个 Modbus TCP 从站（可用配套 PySlave 或任意 Modbus Slave 模拟器），默认监听 `127.0.0.1:1502` 或 `502`。
3. 打开解决方案 `*.sln`，还原 NuGet 包（NModbus4、LiveCharts2、System.Data.SQLite.Core 等）。
4. F5 运行，输入对应 IP/端口，点击“连接”。
5. 勾选“报文调试”可查看底层 TX/RX 十六进制报文；下拉框选点位并点击“查历史”可查看历史曲线。

## 💡 核心技术点总结

- Stream 拦截实现无侵入报文监控；
- 动态缓冲区 + 长度字段解决 TCP 粘包/半包；
- SQLite 并发写入 `lock` + 事务 + 变化才存；
- 毫秒级时间戳防止高频采集排序乱序；
- .NET Framework 4.8 升级 .NET 8 解决第三方渲染库依赖兼容问题。

## 📌 项目演进记录

- 初版：.NET Framework 4.8，基础 Modbus 通信与 SQLite 存取；
- 重构：升级 .NET 8，加入 LiveCharts2 实时/历史曲线、Stream 报文抓取、自动重连状态机；
- 配套：独立开发 Python PyQt5 Modbus TCP Slave 仿真器用于波形/噪声测试。

