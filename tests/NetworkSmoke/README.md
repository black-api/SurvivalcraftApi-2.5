# Windows 双进程联机冒烟测试

本测试在两个真实 Windows 游戏进程中运行，使用不同的玩家身份和本机 UDP。默认两端都运行 API，也可指定独立恢复构建做双向验证。需要能运行游戏的图形桌面、.NET 10 目标框架和 PowerShell 7.4 或更新版本。测试会打开两个小型游戏窗口。

## 运行

在仓库根目录执行。已有当前版本的 Windows Debug 构建时可以跳过第一条命令。

```powershell
dotnet build Survivalcraft.Windows -c Debug
./tests/NetworkSmoke/Run.ps1
```

脚本只构建启动钩子，直接引用指定游戏目录的程序集。默认执行 20 轮，快速复查可使用 `./tests/NetworkSmoke/Run.ps1 -Rounds 1`。检查其他 Windows 构建时，用 `-GameDir` 指向包含 `Survivalcraft.dll`、依赖项与 `Content.zip` 的输出目录。

## 与 2.5.45.0 恢复构建联机

先独立编译 Survivalcraft-recovery 的 `cc7b5c6`，将 `-RecoveryDir` 指向其 Windows 游戏输出目录。该目录需要包含 `Survivalcraft.dll`、`EntitySystem.Android.Net.dll`、其余运行依赖和配置文件。例如在仓库根目录执行以下命令，按实际位置替换两个目录。

```powershell
./tests/NetworkSmoke/Run.ps1 -GameDir 'D:\build\API\Windows' -RecoveryDir 'D:\build\recovery\net10.0-windows' -Rounds 2
```

脚本先让恢复版开服，随后交换房主和客户端。每个方向独立运行指定轮数，至少两轮才会覆盖重连。两边分别加载实际资源，并在退出后对比恢复版 80 个网络模板编号。恢复版需要有向 `Tests` 开放的内部测试接口。其 `cc7b5c6` 窗口创建代码误将扩展结构传给 `RegisterClassW`，测试钩子会检测该声明，用恢复版自身的窗口回调调用 `RegisterClassExW` 预注册。测试不修改任何游戏程序集。

恢复版 `cc7b5c6` 作为房主时，第二次加入可能出现 `entity dropped` 警告。该构建的 `EntityDataList` 空构造函数没有初始化实体列表，恢复版双端也能复现。重连测试检查玩家编号、重新进入游戏和同步，不保证恢复版房主完整保留此前的角色装备与位置。

## 检查范围

1. 房主创建平坦世界，设置随机密码和端口，关闭局域网和互联网列表广告。默认使用创造模式，也可指定 `-GameMode Survival` 或 `-GameMode Adventure`。客户端通过 `127.0.0.1` 直连，检查实际接收的游戏模式。
2. 房主 Alice 使用女性角色，客户端首次连接创建男性角色 Bob，以后各轮使用同一身份重新加入。客户端核对双方实际生成的角色模板。每次都检查角色编号、双方玩家实体、客户端本地身份、唯一视图、键鼠输入路由、预测器释放和身体状态发送。
3. 客户端收到区块基线后，房主修改附近方块，客户端核实坐标与新值。测试在 `ComponentInput` 更新后注入短暂的行走输入，确认双方观察到水平位移，且服务器将 Bob 标记为正在游戏。没有模拟操作系统按键。
4. 客户端主动离开。房主等待名单恢复单人，客户端检查项目已释放且本地没有产生世界。最后一轮房主保存并停止服务器。两端均正常退出且输出预期的通过记录时脚本才会成功。

文件标记只供测试协调时序和对照期望值。连接、世界、角色移动和方块数据走游戏自己的网络路径。本测试不覆盖不同设备、商店零售版客户端、外部模组或公网发现。

## 隔离与日志

每次执行均在 `tests/NetworkSmoke/bin/Smoke/<随机目录>/` 下创建独立的 `host` 和 `client` 副本，仅复制游戏运行文件。API 预置独立的 `doc/Settings.xml` 并关闭文件关联。恢复版改用测试目录中的 `data`，禁用错误上报。两个子进程使用 `DOTNET_STARTUP_HOOKS` 加载测试钩子，HTTP 和 HTTPS 代理均指向本机端口 1。用户的模组、设置与存档目录不参与测试。

脚本输出本次测试路径。根目录 `versions.txt` 记录双方游戏程序集的 SHA-256。双方的 `templates.txt` 和 `smoke.log` 分别记录模板表和每轮测试结果。游戏日志在 API 的 `Bugs/Game.log` 或恢复版的 `data/Logs/Game.log` 中。单阶段超过 60 秒会报告失败。每次运行保留副本和日志，确认无需排查后可以清理对应随机目录。
