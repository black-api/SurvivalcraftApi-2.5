# Windows 2.5 回归测试

从仓库根目录使用 .NET 10 SDK 运行控制台测试项目。每个测试组在独立进程中运行，完整套件在任一组失败或超过 120 秒时返回非零退出码。

```powershell
dotnet run --project tests/Survivalcraft.Tests -c Debug
```

单独运行某组时将组名传给程序。修改引擎、游戏或内容文件后，请先重新构建。

```powershell
dotnet run --project tests/Survivalcraft.Tests -c Debug --no-build -- ApiMigration
dotnet run --project tests/Survivalcraft.Tests -c Debug --no-build -- Session
```

| 测试组 | 覆盖范围 |
| --- | --- |
| Assets45 | 从构建产物 Content.zip 加载 XML 控件、英语语言包、词库和联机错误信息，核对统计行字号、换行、动态标签和联机界面正文缩放 |
| ApiMigration | 世界升级、备份和幂等性、动态方块 ID、模组配置与模板表校验、原版实体生成包双向比对、更新权限、过期效果、损坏的压缩包 |
| Session | 进程内的真实房主和客户端会话，在同一对端点上连续开启和关闭 20 次，覆盖发现、握手和多片世界快照 |
| Core | 注册表和对象池、消息编解码、背包半堆拖动与回滚、区块样本、时钟、模拟、引擎、爆炸和客户端集合 |
| Boundaries、Replication、NetworkContracts、Authority | 边界值、复制状态、权限和消息契约 |
| Hosting、NetworkUi、TerrainTransfer | 房主状态、界面、区块传输 |
| Furniture、PlayerMotion、ShaderAndMining | 家具、移动、挖掘和放置预测、着色器类型映射 |
| StorageAndAudio、ExternalServices | 包路径、图像解码、内容提供器和主线程调度 |

基础用例与 Registry.tsv、Chunk-e33c77f.bin 来自 Survivalcraft-recovery 的 cc7b5c6。平台测试使用 API 实际采用的 Silk.NET OpenGL ES、ImageSharp、System.Text.Json、BitmapFont.Clone 和 Dispatcher。测试不依赖恢复工程的 D3D11 包装器、RawRgba、SimpleJson、字体内容写入器或商店状态刷新。

VanillaEntities.tsv 从独立编译的原版 2.5.45.0 恢复工程 cc7b5c6 导出。每行依次为模板编号、名称和单条 EntitySpawnMessage 的十六进制数据。NetId 为编号加一，玩家索引为 2，IsYours 和 PlayIntro 均为真。方块实体坐标为 (-2, 65, 17)，其他实体使用原模板的默认身体数据。IntroShip 没有身体，用短横线标记。更新样本时请从独立对端导出，避免把本项目的实现重复用作预期值。

Session 使用 Comms.InProcessTransmitter，在接收并校验世界快照后到达 BuildingProject，随后验证离开和关闭。它不启动图形窗口，不访问公网。真实 UDP、角色生成和原版恢复构建互通可用[双进程测试](../NetworkSmoke/README.md)验证。ApiMigration 使用临时世界和模拟的模组元数据，不能代替真实第三方模组加载测试。
