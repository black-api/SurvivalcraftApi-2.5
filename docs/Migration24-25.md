# Survivalcraft API 3-M 一次性迁移到 2.5.45.0

> 本文记录实施前的方案及当时的分析边界。已落地的功能、验证结果与限制见 [2.5 升级与联机](Upgrade25.md)。

## 决策与证据边界

以 API 36bbd3ef 为落地基线。对照仓库 C:/Users/tk34/Desktop/Survivalcraft-recovery，左侧 28536ce 的 AssemblyInfo 为 2.4.10.5，右侧 cc7b5c6 的 Survivalcraft.csproj 为 2.5.45.0。时间顺序与升级方向相反。取差异用 git diff -w 28536ce cc7b5c6 -- src。只比较这两个树中的 src，仓库外围工具和测试按右侧版本引用。恢复工程含 Windows 适配和人工恢复，无法把所有变动都归因于官方升级。

建议一次集成、一次对外发布、一次世界版本切换。内部按下表分提交，所有门槛通过前不向用户发布中间版本。目标为保留 API 单机与模组能力，增加房主和客户端，纯原版内容配置争取协议 7 双向互通。带改变模拟或内容的模组先限同配置 API 对端。互通属于验收目标，尚未实测。独立专服、自动分发模组和跨版本混房不作为本次切换依赖。

## 全量源码差异索引

[逐文件表](Vanilla24-25.csv) 对应旧树 1637 文件、新树 1954 文件，共 2183 行数据。路径相对于 src。优先同路径，再按项目内唯一同文件名匹配。未匹配项仍可能是重命名、拆分或合并。API 候选来自 Engine、EntitySystem、Survivalcraft 共享目录，不含平台目录。新增与消失声明按正则提取名称，钩子只识别直接传入字符串的 HookAction。新旧词元为集合差，便于发现常量、调用及条件变化，无法反映顺序和次数。空列不能证明行为未变。

|项目|字节相同|词元相同|词元变化|新增|移除|二进制包变化|
|---|---:|---:|---:|---:|---:|---:|
|Engine|7|313|128|2|4|0|
|EntitySystem|0|14|6|0|2|0|
|Survivalcraft|3|439|497|471|223|1|
|Comms|0|0|0|73|0|0|

先筛待合并 631 对，其中 69 对对应的 API 文件检测到钩子，57 对没有共享层同名文件。497 对游戏变化中 100 对出现新增网络标识，这个数字不含新文件也不覆盖全部间接依赖。优先按新网络标识、API钩子筛交集，再检查仅有方法体变化的行。766 对仅空白等采用轻量分词，保留普通字符串，未做完整 C# 语法等价证明。移除项含整批 Valve.VR 绑定、生成文件及界面迁移。新增项只有 ValueTupleSerializer.cs 在 API 共享目录中发现同名文件。禁止把整棵树直接覆盖到 API。

本表完成文件覆盖和静态初筛。未逐方法证明 631 对的语义差异，未展开 Game.Content.pak 内部条目，未运行两个版本或构建 API。下列为已识别的功能变化与实施决策。实施前先补齐剩余差异核验，不能把候选数量当成有效功能数。

## 合并顺序与交付条件

### 0　冻结基线和差异裁决

保留三个独立工作树。先记录各平台现有构建结果、公开类型和成员签名、模组加载顺序、Hook 名称和调用次数、方块 ID 表、模板 GUID、原存档读写结果、单机帧耗与内存。选取空白世界、老区域文件、模组方块和家具、多人分屏、损坏设置五类样本，保留只读母本。

按命名空间、类型、参数签名复核表中旧新方法。忽略临时变量名和等价语法糖前先核实求值顺序、溢出、浮点、异常和资源释放。将每个差异标为移植、API 已具备、保留 API、平台替代或反编译噪声，附测试编号。对缺失同名项追到平台实现或第三方依赖。新增和移除项按调用方反查。任何未裁决的存档、协议、模拟差异阻止发布。API 的 ComponentVitalStats 已有 2.4.10.9 高海拔修正，旧树不能充当 API 的完整祖先。

### 1　工程与引擎

- 复用 build/Common.props、Survivalcraft/Survivalcraft.props 和五个平台项目。共享源码已用通配符，避免重复 Compile。建立独立 Comms 项目，纳入解决方案和平台引用，检查 NuGet 依赖和发布目录。分别追踪 Comms 与 Comms.Drt 被游戏实际引用的类型，保留两者依赖闭包。恢复仓库的 Windows SDK、WinRT、manifest、试玩开关不直接迁入共享工程。
- Engine 的 D3D11Wrapper、Wrapper、ShaderParameter、缓冲区和纹理改动与四个 Lit/Unlit 着色器一起核查。保留现有图形后端，按实际缺少的顶点布局、批次绘制、常量绑定能力补齐。分别测试地形、透明物、文字、裂纹和设备恢复。Windows 原始鼠标、多键鼠、XInput、DPI 和计时器只在对应平台评估。保留 Android 震动、触摸、存储权限及现有 VR 能力。
- 检查 DynamicArray 容量、Vector2/3.Reflect、BitmapFont 字形与代码范围、Storage 数据目录。InputArchive/OutputArchive 增加外部对象 ID 映射，测试共享引用、循环引用、未知 ID。对照现有 ValueTupleSerializer 的注册和字节布局，避免同类型注册两次。音频、图片和 Vorbis 等内嵌库差异用 API 所用实现做样本回归。
- EntitySystem 的 Entity、Project 增加组件及模板错误上下文，保留 API 事件和异常链。ValuesDictionary.Copy 核验嵌套覆盖、缺失类型及对象隔离。XmlDatabaseSerializer 兼容 mscorlib、System.Private.CoreLib、netstandard 名称并核对排序。ProceduralValue 测缺失参数。用旧模组模板跑加载、复制、实例化、保存和重载。

### 2　先固定协议与资源契约

- 以 LocalIdentity.CurrentProtocolVersion = 7、MessageRegistry.MaxId = 1023、tests/Survivalcraft.Tests/Registry.tsv 为基准。Network/Messages 有 73 个文件，分别核验编号、分区、方向、字段顺序、枚举底层类型、可选字段、长度与哈希。注册器扫描 Message 所在程序集，协议类型留在游戏程序集，裁剪构建保留反射类型。模组消息不得混入原版注册表。
- 对照两份 pak 的内容目录、类型和解码后散列，输出新增、删改和同名覆盖表。将差量转成 API 的 Content/Assets 和资源读取器可用形式。先合并 Database.xml 的子系统、组件与依赖，再核对方块表、配方、字体、语言、纹理、声音和 XML 控件名。维持基础资源先装载、模组后覆盖。禁止以整包替换 API 内容。用 Upgrade45.Assets 的五组 XML 控件断言验收。
- 分开处理游戏版本、世界序列化版本、协议版本和 API 包版本。VersionsManager 从程序集主次版本取得序列化版本。核实 Survivalcraft.props 与 Properties/AssemblyInfo.cs 各平台生效来源，目标游戏版本 2.5.45.0、世界 2.5。先验证旧模组程序集绑定与版本判断，发布前统一切换，避免双重生成属性。

### 3　世界、区块与存档

- VersionConverter24To25 仅写 Project.xml 的 Version。沿用 API 旧转换链，先在副本试读，再写版本并重开验证。保留未知模组 XML 节点、玩家、模板和附加文件。不要因版本升级批量重写全部区块。
- Terrain 的内容掩码仍为 1023，数据起始位 14。TerrainSerializer23 转用 ChunkCodec。API 仍有虚方法 CompressChunkData、旧 Chunks32fs.dat 和区域存储路径。保留虚方法及存储层，在默认实现接入经过对照的编解码。磁盘、网络分开验证，网络不能直接复用模组自定义磁盘格式。
- 每块 65536 cells、256 shafts，原始上限 262400 字节，缓冲 262401，编码上限 296224，最大游程 271。用 Chunk-e33c77f.bin 和边界游程、截断、负坐标、高数据位、未知 ID 样本做双向读写，比较解码后的数组。已知内容缓存应在模组注册结束后生成，切换配置时失效。未知模组内容先阻止覆盖原档并报告。
- TerrainChunk 增加数组租还、复制和 Version。TerrainUpdater 接入网络操作队列、取消、释放及过期版本检查。后台线程只产出独立数据，主线程提交。先接收基线再应用增量，重复、乱序和卸载后到达的更新不能复活旧块。SubsystemTerrain 区分权威写入、预测写入和网络回放。批次结束再刷新光照、网格和邻接更新，直接写单元和附加数据同样要通知同步层。
- WorldsManager 对导入路径、保留设备名、服务器私有数据、快照和嵌入资源分别过滤。GameManager 在所有手动、自动、退出和异常保存入口检查 IsSaveAllowed。远端临时世界禁止写入本地世界，房主处理最后一人退出、自动保存和跳过保存。验证导出包不含房主管理数据。

### 4　运行角色、时钟与生命周期

- 在 GameManager.LoadProject 旁接入 LoadNetworkProject、CompleteLocalWorldLoad 和释放状态。保留 ProjectXmlLoad 两种签名、OnProjectLoaded、实体增删事件和 PlayedTimeTracker。会话取消、加载异常、退房和重连都要解除订阅、关闭连接、回收缓冲并清理临时世界。连续开关世界检测回调累积。
- UpdateOrder 插入 NetworkReceive = -90 和 NetworkSend = 1000，保留 API FloatUpdateOrder。收包发生在 Reset 后、玩家更新前，发送在视图与高亮后。暂停期间仍处理必要通信。按 NetScopes.ShouldUpdate 接入 Authority、Presentation、Simulator、OwnerOrAuthority、LocalPlayer，多个标注冲突报错，未标注默认 Everywhere。逐项检查未标注的模组更新器，避免远端重复扣物或生成实体。
- SubsystemTime、SubsystemGameInfo、TimeOfDay 统一普通、暂停、快进、睡眠人数、无身体玩家、加入退出中玩家和时钟修正。保留 API 固定步长控制。远端插值走 EntityRenderClock，预测校正走 LocalPlayerPredictor，参考发送周期 0.05 秒、平滑 0.15 秒。分别验证低帧率、长暂停、房主切后台与恢复。

### 5　会话、身份与复制

- LAN 广播、互联网目录、手动地址、最近服务器和房主状态接到 ServerBrowser、ServerSession、ClientSession。按 HandshakeValidator 核验运行状态、协议、注册表哈希、序列化版本、自连接、随机数、密码证明、玩家 GUID、封禁、名称、视距 32–1024、客户端类别和容量。保留拒绝原因及双方版本提示。测试端口占用、取消加入、断线重连、房主退出。
- SettingsManager 持久化 PlayerGuid、PlayerName，处理读取失败、重试及坏文件备份。SubsystemPlayers 管理远端创建、停放记录、重入、离线玩家和举报。分离账号标识、角色、会话和短期实体 ID。检查本地分屏、同名与重复登录。
- Network/Replication 的 57 个文件按世界快照、地形、玩家名单、实体、移动方块、掉落物、投射物和显示状态接入。WorldSnapshotBuilder 到 ClientWorld 建立模板和玩家依赖后再放行增量。EntityInterest 控制可见集，EntityReplicator 发送生成、状态与移除，EntityMirror 按 ID 维护生命周期。测试视距往返、实体先移除后收到旧状态、骑乘依赖和远端身体上限。
- 接入带宽预算、队列上限、工作线程上限、限流与统计。慢客户端不得拖住模拟线程。对 Browser 单独验证传输能力，无法提供对应套接字时保留单机并明确禁用不可用入口。Android、iOS 验证局域网权限和后台恢复，Linux 验证路径、输入及网络绑定。未实测的平台不标为联机可用。

### 6　玩法和模组边界

|路径|移植行为|必须保留与验证|
|---|---|---|
|输入、ComponentMiner、SubsystemBlockBehavior|本地请求、房主校验、结果回传。挖掘开始/取消/完成、瞄准、命中、放置、方块和物品编辑分开处理|OnMinerDig、OnBlockDug、BeforeMinerPlace、OnMinerPlace、OnMinerHit 等维持原签名与单机顺序。保留 BlockPlacementData 使用 new() 初始化。预测只做可撤销表现，确认时避免重复挥手和音效|
|身体、移动和生物|姿态历史、追逐接触、碰撞推力、骑乘、生命、燃烧、睡眠、出生与装备状态|AI、伤害和掉落只在权威端提交。模型、脚步和粒子在表现端播放。保留 API 体力及移动修正|
|背包、熔炉、服装、创造栏|Network/Sync 共 45 个文件，按槽位记录、操作请求、差量提交和 UI 会话拆分|检查槽位归属、距离、数量和关闭后的迟到请求。拒绝后恢复权威物品，重复操作不复制物品|
|家具、电路和编辑器|家具构建会话、集合、设计记录，标牌、存储器、真值表、电池和延迟门编辑，LED 与七段显示同步|测试设计引用、分批到达、越权编辑、显示电平。客户端回放不得二次驱动电路|
|爆炸、天气、武器与特效|爆炸许可与云、冲击、投射物轨迹、声音、天气、时间及批量效果事件|核对友伤、岩浆、爆炸限制，房主与本地客户端各播放一次。检查 Block.BreakProbability 和工具损耗调用点|

联机兼容建议采用两个明确配置。原版配置保持协议 7 原始消息集和内容映射。API 扩展配置在独立协商入口比较模组标识、版本、内容散列、方块 ID、模板和同步组件版本。差异须在加载世界前报告。无法判定只影响外观的模组先按会影响模拟处理。JS、Harmony 和本地 DLL 都需覆盖测试。不得向原版连接追加自定义握手字段。对依赖私有字段或方法体补丁的模组单独列出重编译或适配要求。

### 7　界面和内容

设置、帮助、图鉴、配方、玩家等 Screen 转为 Dialog。保留旧 ScreensManager 名称和可调用入口，通过适配层打开对话框，维护返回栈、焦点、暂停和手柄导航。新增 JoinGameScreen、HostGameDialog、JoinProgressDialog、HostAwayDialog、NetworkStatisticsDialog、NetworkPlayerWidget、PastPlayersWidget。覆盖触摸、鼠标、键盘、分屏和中文长文本。

Words 下的 NameFilter、WordList、WordChanges、WordInput 及管理器分别验证名称与聊天规则、词库更新失败回退、空词、换行和候选输入。检查举报、踢出、封禁和历史玩家。DocumentsExternalContentProvider 与 API 原有社区、磁盘及移动端入口按能力映射，保留模组安装与资源覆盖流程。

## 一次发布的验收与回滚

|门槛|执行与通过条件|
|---|---|
|构建|五个平台分别构建，核对共享工程、Comms、资源和反射裁剪。未装平台 SDK 的结果明确记录为未验证。对比旧公开成员清单，破坏项逐一处理|
|协议|引入右侧 tests/Survivalcraft.Tests 的 NetworkContractsTests、BoundariesTests、Upgrade45 和 Registry.tsv。对比注册表与序列化样本。API 房主接恢复版客户端、反向组合、API 双端各跑一次；有独立原版程序时再做原版双向实机验收|
|世界|TerrainTransferTests、StorageAndAudioTests、旧区域及模组存档副本。升级后保存两次再重开，比较方块、附加值、玩家、家具、库存和时间。远端退出前后本地世界目录无新增存档|
|模拟|AuthorityTests、ClientTests、PlayerMotionTests、ReplicationTests、FurnitureTests、ExplosionTests。正常网络及延迟、丢包、重复、乱序下验证最终一致，拒绝动作无永久残留|
|生命周期与 UI|HostingTests、NetworkUiTests、ExternalServicesTests、Upgrade45.Assets。连续加入退出 20 次，检查线程、端口、订阅、池化数组、内存趋势和保存次数。检查无网络时单机可用|
|API 回归|同一批旧 C#、JS、Harmony 模组测无模组单机、带模组单机、同配置联机和不匹配拒绝。记录关键 Hook 次数和参数，比较单机帧耗、地形吞吐和内存；明显退化须定位后再放行|

上表测试名来自恢复仓库，需适配 API 的资源、类型和启动环境。次数为建议验收值。全部通过后冻结版本、资源清单和构建产物，同批发布游戏、依赖、兼容清单和迁移说明。首次打开旧世界前备份世界全目录、设置、模组及映射表，检查空间和备份可读性。只在副本完成转换和重开后切换目录。失败保留诊断副本并继续使用旧档。若发布后发现存档损坏、物品复制、权限错误或协议错配，停止联机与写入，恢复旧程序和配套备份。保留 2.5 新进度供后续恢复，不能靠降低 XML 版本回退。
