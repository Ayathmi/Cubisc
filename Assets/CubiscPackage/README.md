# Cubisc · Unity 运行包

本仓库直接编译 `Assets/CubiscPackage`。给其他 Unity 6.7 工程分发时，使用 `com.meowbrew.cubisc-0.6.0.unitypackage`。同一项目只保留一份 Cubisc 源码。

1. 在目标工程准备 UniTask 2.5.11、UGUI 2.7.0（含 TextMeshPro）和 Newtonsoft Json 3.2.2。保留 Unity 内置 Audio、Video、Image Conversion、UnityWebRequest Audio 模块，通过 **Window → TextMeshPro → Import TMP Essential Resources** 导入字体资源。`.unitypackage` 内的 `package.json` 记录版本与依赖，导入时不会自动安装依赖。
2. 选择 **Assets → Import Package → Custom Package…**，打开 `.unitypackage`，保留全部条目并点击 **Import**。编译完成后可通过 **Cubisc → Tests → Transfer** 验证故事交接。
3. 导入后文件位于 `Assets/CubiscPackage`。包内包含运行时、Unity 导入工具、测试和说明。Windows 创作端单独分发，故事包（.zip 或 .cubisc）通过 **Cubisc → Import Story Package** 接收。

从 Cubisc 源工程重新导出时选择 **Cubisc → Build → Export Unity Package**，或在 Unity 批处理模式使用 `-executeMethod Cubisc.Editor.RuntimePackageBuild.Export -cubiscPackageOutput "<输出路径>.unitypackage"`。

## 把对话放进游戏场景

1. 导入 Studio 导出的故事 ZIP 后，在 Project 窗口选中生成的 `project.json`，执行 **Cubisc → Create Dialogue Player**。该操作在当前场景创建全屏 Canvas、对话播放器和所需的输入组件，并按资产 ID 绑定图片、音频和视频。可通过 Unity 撤销。
2. 按 Play。点击对话框补全正在逐字显示的 TMP 正文，再次点击推进，遇到选项时手动选择。底栏可切换自动播放、快进和快退，点击「停止」恢复手动。对话日志按时间倒序排列，点击一行回到该句，恢复当时的分支、变量和画面。改选后日志只保留新路线。
3. 点击「存档」新建或确认覆盖普通存档。「读档」只列出当前项目的记录。每个项目有一个独立的快速槽，「快速存档」直接更新该槽，「快速读档」立即恢复。文件位于 `Application.persistentDataPath/saves`，不设槽位总数上限。日志按 ID 保存，正文和说话人从当前故事解析。单个 JSON 槽位上限为 16 MiB。
4. 在 Inspector 中可指定字体、英文控制栏、自动阅读时长及快进间隔。请为发布平台提供覆盖剧情字符的字体。使用自己的加载器时可在 Canvas 下创建全拉伸的 `DialoguePlayer`，调用 `player.Play(project, id => textures[id])`。该方法借用纹理，释放由加载器负责。

向导按需添加 `UnityDialogueMedia` 和 `GameAudio`，在场景中序列化素材 ID 与 Clip 的映射。程序化创建时，可在 `Play` 前调用 `GameAudio.Configure`、`UnityDialogueMedia.Configure` 和 `player.SetMedia(adapter)`。自定义 `IDialogueMedia` 也可通过 **Media Adapter** 接入，`Present` 返回 true 后，用原始步骤和访问号调用 `MediaEnded`。

游戏通过 [VideoPlayer](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Video.VideoPlayer.html) 解码 VideoClip。Studio 用同一接口打开工作区文件。独立视频直接播放内嵌原声，分镜视频静音，配乐通过音轨单独编排。分镜与背景的静态图片采用同一居中裁切，视频完整显示。按[目标平台](https://docs.unity3d.com/6000.0/Documentation/Manual/VideoSources-FileCompatibility.html)选择编码。建议 Windows、Android 使用 MP4 / H.264，Linux 使用 WebM / VP8 + Vorbis。

`AnimatePortrait` 通过 `actorName` 指定在场角色。`animation` 可用 `Fall`、`Stand`、`Jump`、`LeanLeft`、`LeanRight`、`Restore` 和 `Flip`。翻转指定 `assetId` 时在中点换图。动作不阻塞剧情，需要串行动作时插入 `Wait`。

## 在运行中的游戏里打开本地故事包

独立应用 **Cubisc Player** 放在源工程的 `Assets/CubiscPlayer` 下，单独发布。这里的 Unity 运行包提供动态加载、渲染、菜单和存档接口。宿主自行管理游戏库与运行生命周期。

在已配置 EventSystem 和 Canvas 的场景中，先创建全屏的 `DialoguePlayer player`。下面的调用放在宿主的异步方法内，`directory` 为尚不存在的新目录，`files` 由会话持有。

```csharp
StoryProject project = await UniTask.RunOnThreadPool(
    () => StoryTransfer.Import(packagePath, directory, null, token));
files = new FileStoryAssets(project, directory);
await files.PrewarmAsync(token);
var saves = new StorySaveStore(Application.persistentDataPath);
player.SetReading(english: false, typingCharactersPerSecond: 36,
    autoDelay: 1.5f, fastDelay: 0.14f, skipUnread: false);
player.PlayFiles(files, saves, slotId: null);
```

- 引用 `Cubisc.Transfer`、`Cubisc.Story`、`Cubisc.Presentation`、`Cysharp.Threading.Tasks` 和 `UnityEngine`。接收成功后，自己保存恢复出的 `project.json` 和安装索引，后续不必反复解包。
- 在主线程预热图片并调用播放接口。传入存档 ID 可以直接恢复，避免重放开场。按需调用 `player.Pause(true)`。关闭会话时先停用并销毁播放对象，再调用 `files.Dispose()`。取消或失败也应释放已创建的资源。
- 在 1920 × 1080 设计画布上调用 `ReleaseMenuView.Draw` 可以复用 Studio 的主菜单，按钮按开始、继续、读档、设置、返回排序。以 `GameAudio` 播放菜单音乐时，先调用 `files.Bind(sound)`，再调用 `sound.PlayLoop(project.release.musicAssetId)`，进入正文前停止循环。
- 文件模式固定通过 Unity Audio 按需读取 WAV、MP3、Ogg Vorbis，视频通过本地 URL 播放。预绑定模式仍可选择 Wwise。图片支持 PNG/JPEG，单张文件最大 64 MiB，像素总量最大 33,554,432。图片缓存以 192 MiB 为回收目标，正在显示的图层和过渡会继续持有纹理。

## 引用边界

| 程序集 | 作用 |
|---|---|
| `Cubisc.Framework` | 作用域、控制器、命令、事件、UI 导航。使用异步 API 时同时引用 `UniTask` |
| `Cubisc.Story` | 剧情数据、图校验、子图、执行器、快照与本地文件 |
| `Cubisc.Presentation` | 共享 UGUI 画面、对话控制栏、对话日志与游戏播放器 |
| `Cubisc.Transfer` | 读取 v3 和 v4 故事包，导出 v4，依赖 `Cubisc.Story` |
| `Cubisc.Transfer.Editor` | Unity Editor 的技术接收菜单，在发行 Player 中排除 |
| `Cubisc.Audio` | 音频队列与播放适配接口 |
| `Cubisc.Motion` | UGUI、TMP 与 Transform 的补间、停止和复用。见 [接入示例与分配边界](Runtime/Motion/README.md) |

## 0.6.0 数据与运行约定

新版故事包使用第 4 版协议，最低执行器版本为 `4.0.0`，存档使用第 4 版。包版本号与数据版本分别管理。

- **修订和存档**　Studio 成功写入工作区时递增 `StoryProject.revisionId`。`contentVersion` 是显示标签。游戏侧可用 `new StorySaveStore(Application.persistentDataPath)` 写本地槽位。`saveVersion=4` 使用稳定 ID 保存游标、分支记录、变量和画面，记录后台分镜与独立视频的位置。加载时会拒绝更高的修订号或失效的引用。
- **CG 动效**　`ShowCG` 选择图片并入场，`HideCG` 让当前图片退场。两条指令分别使用 `cgTransition` 和 `durationMs`。支持 `None`、`Checker`、`Brush`、`Black`、`White`、`Radial`、`Horizontal`、`Vertical`，范围为 0 至 60000 毫秒。过渡随对白推进，存档和回退可还原进度。Studio 中 CG 和 `Wait` 时长按秒输入，数据层使用整毫秒。
- **局部变量**　`Variable.ownerId` 为空时全局可见，非空时仅对 `Node.parent` 与其相同的节点可见。值按变量 ID 保留到本轮结束。子图资产通过 `SubgraphAsset.variables` 保存局部定义，实例化时生成独立 ID。用 `StoryGraph.Visible` 筛选，用 `StoryGraph.CanName` 验证名称。拆包时变量提升到上层，名称冲突需先解决。
- **选择标题**　`DialogueSkin.showChoiceTitle` 默认为 true，`Node.choiceTitleMode` 支持 `Inherit`、`Show`、`Hide`。自定义视图可用 `project.ui.ShowsTitle(node)` 判定是否显示标题。`Entry` 无输入端口，不接受回连。
- **场景和角色**　`SetScene.assetId` 设置背景，空 ID 清空。`SetCast.cast` 依次列出角色，空列表清空。`spacing` 表示自动均分后的附加间距。未隐藏的同名说话人可自动突显，单句 `Say.focus` 优先。`StoryProject.ui` 引用对话框、普通选项和悬停选项图片，字号和尺寸以 1920 × 1080 为基准。
- **变量和分镜**　`StoryGraph.RenameVariable` 保持变量 ID 不变，同步更新正文及子图资产中的占位符。条件、变量增减、选择项和分镜引用使用 `id`。`Option.condition` 决定选项是否出现，提交时再次校验。全部选项均有条件时需要连接保底出口。
- **指令组**　段落的 `steps` 按显示顺序存放。`op="Group"` 的组头使用 `id` 和 `commandName`，直接子项用 `commandId` 指向组头。`StoryGraph.CommandLayout` 提供层级与连续区间。用 `PackCommand`、`MoveCommand` 和 `UnpackCommand` 操作完整区间。组头跳过执行，折叠状态只影响编辑器显示。`DialogVisibility` 通过 `value` 的 0 和 1 隐藏和显示对话框。
- **子图资产**　对已有子图调用 `StoryGraph.SaveSubgraph(project, groupId, name)`，再用 `InstantiateSubgraph(project, assetId, parent, x, y)` 创建实例。`ApplySubgraph` 用实例内容更新资产和其他实例，已连接的外部端口受保护。`RevertSubgraph` 只还原当前实例，`DetachSubgraph` 切断关联。运行时沿实例的实际节点和端口执行。
- **播放和中断**　`PlayStoryboard` 和 `PlayVideo` 的 `background=true` 允许故事继续。宿主按 `StoryRunner.BackgroundBoard`、`BackgroundVideo` 及各自进度同步呈现。`StopStoryboard` 清除后台分镜及其音轨，不提交结束 CG。`StopVideo` 只清除独立视频。`HideCG` 清除独立 CG 层，保留场景背景。宿主收到 `StopAudio` 时，应停播并清空 `lane` 对应的队列，`All` 表示全部通道。Studio 的 `Preview.cs` 提供具体接入示例。
- **分镜曲线**　`FilmTime` 提供 24、25、30、60 帧时间码、修剪和拆分，范围含起点、不含终点。`Clip.animated` 的位 0 至 6 依次代表水平位移、垂直位移、宽度、高度、等比缩放、旋转、不透明度。`pose` 保存静态值，每个 `FilmKey.channels` 只记录该帧实际有键的属性。`FilmTime.Animate` 开关单项动画，关闭时采样为静态值并清除该项的所有键。`FilmTime.Write` 修改数值，`FilmTime.Pose` 在片段内按帧采样。入、出切线可指定斜率，未设置时使用相邻两点的直线斜率。解码、合成和着色器由宿主呈现层执行。
- **声音**　每路队列可等待 64 项。**Project Settings → Cubisc** 切换 Unity Audio 或 Wwise，配置 SFX、Music、UI 的 0–10 音量、RTPC 和事件映射。Studio 固定使用 Unity Audio。详见[音频接入](Audio.md)。

### 变量与对白变体

`Variable.type` 可取 `int`、`float` 或 `string`。整数使用 `default/min/max`，浮点数使用 `floatDefault/floatMin/floatMax`，字符串使用 `stringDefault`。数值累加后限制在上下限内。字符串可赋值、追加和区分大小写地比较相等或不等。指令、条件和选项效果根据变量类型读取 `value`、`floatValue` 或 `stringValue`。宿主可通过 `runner.ValueText(id)` 读取显示值，用 `runner.TrySetValue(id, text)` 修改本局数据。浮点小数点固定为 `.`。

在说话人、对白、变体、选项和结局中写 `{name}`。名称区分大小写，`{{name}}` 会显示字面量 `{name}`。替换一次后不会继续展开变量值中的花括号。自定义展示端读取 `runner.SpeechText` 和 `runner.SpeechSpeaker`，选项用 `runner.FormatText(option.text)`。自动播放按实际显示的文本计时。

每条 `Say` 的 `variants` 依次匹配。可指定上一节点的 `nodeId` 和 `optionId`，或用 `condition` 比较本局变量。两者都指定时需同时满足。选项效果先执行，再在运行到具体对白时判断条件。只采用第一条命中的变体，否则显示基础台词。只有紧接选项的目标段落能匹配该选项。跨多个段落的分支记忆请写入变量。

日志和存档按变体 ID 和说话时的变量值恢复台词。存档未加密，字符串变量也会作为明文记录。使用 `store.ForProject(project.projectId, project)` 可获取含实际显示台词的存档标题。

### 立绘与说话人

`Portrait.offsetY` 使用 1080 高度基准，范围 −1080 到 1080。正值上移，负值下移，0 为底部对齐。非活动角色在偏移基础上再下沉舞台高度的 3.5%。

`Portrait.enter` 和 `Portrait.exit` 可分别选择 `None`、`Fade`、`Left`、`Right`、`Up` 或 `Down`。方向代表入场起点或退场终点，滑动时同步淡入或淡出。`enterMs` 和 `exitMs` 范围为 0 到 60000 毫秒。默认各淡化 300 毫秒。选择 `None` 或时长设为 0 可立即切换。

`SetCast` 按角色名匹配前后两组立绘。同名角色更换表情或切换突显不会重新入场。隐藏、移除或清空时使用最后一次可见时的退场设置。动画不阻塞后续指令。当前动画随存档、快退和日志跳转还原。自定义渲染器可从 `runner.Portraits.Items` 读取每一帧的立绘位置、透明度和退场状态。直接从段落中间预览时，之前的立绘以完成状态显示。

说话人在变量替换后为空或只含空白时，对话框与日志只显示正文，不保留姓名栏的位置。

### 背景过渡

`project.ui.sceneFadeInMs` 和 `sceneFadeOutMs` 分别控制新图淡入与旧图淡出，默认各 350 毫秒，范围为 0 到 60000。每条 `SetScene` 的 `fadeInMs` 与 `fadeOutMs` 可单独覆盖，−1 继承默认值，0 立即完成。换图时两个过程并行，清空只执行淡出。相同背景不会重复播放。过渡进度可随存档还原。

`DialoguePlayer` 已驱动背景与立绘动画。自定义宿主重绘时调用 `view.DrawScene(runner)`，播放中每帧调用 `view.TickScene(deltaSeconds)`。自行绘制的宿主可改为调用 `runner.TickScene(deltaSeconds)`，每帧只推进一次。

## 注册模型、UI 服务与命令

`CubiscApp.Create()` 创建根容器，自动按作用域注册 `EventBus`、`CommandBus`、`IUIService`。下面的 UGUI 宿主把页面切换注册为命令。把两个不同的页面根对象分别绑定到 Home、Editor，在独立的常驻宿主上挂载脚本。

```csharp
using Cubisc.Framework;
using UnityEngine;

public sealed class Desk : MonoBehaviour
{
    public GameObject Home, Editor;
    sealed class Model { public string Page = "home"; }
    readonly struct Navigate
    {
        public readonly string Key;
        public Navigate(string key) { Key = key; }
    }
    Scope app;
    Controller<Model> controller;

    void Awake()
    {
        app = CubiscApp.Create();
        app.RegisterInstance(new Model());
        var ui = app.Resolve<IUIService>();
        ui.Register("home", Home.SetActive);
        ui.Register("edit", Editor.SetActive);
        controller = app.Bind<Model>(model => ui.Show(model.Page));
        controller.OnCommand<Navigate>(cmd => controller.Model.Page = cmd.Key);
    }

    public void OpenEditor() => controller.Commands.Execute(new Navigate("edit"));
    public void BackHome() => controller.Commands.Execute(new Navigate("home"));
    void OnDestroy() => app?.Dispose();
}
```

注册页面时调用一次隐藏回调。切换成功后仅当前页面可见。同页重复 `Show` 保持原画面。页面激活过程中请勿递归切换。`Bind` 初次绑定、命令或事件处理成功后触发渲染，也可传入实现 `IView<TModel>` 的对象。

## 生命周期与线程

- `RegisterInstance` 默认由调用方释放，传 `own: true` 可转移所有权。`RegisterSingleton` 在注册处创建共享实例。`RegisterScoped` 在每个请求作用域中分别缓存。`RegisterTransient` 每次解析新建。工厂显式接收 `Scope`，不依赖运行时反射。
- 打开文档或预览时可调用 `app.CreateScope()`，结束时释放该子作用域。默认各自拥有独立的 UI、命令和事件。关闭父级时先取消生命周期令牌，再按逆序释放子作用域和拥有的资源。可用 `scope.Own(bus.Subscribe<T>(...))` 绑定手动订阅。
- 所有服务的注册、调用和释放由宿主线程串行管理。后台工作结束后，涉及 UI 的命令应先用 `await UniTask.SwitchToMainThread()` 返回主线程，再更新模型。
- 同一作用域每种命令只注册一个处理器。异步命令通过 `OnCommandAsync<T>((command, token) => ...)` 注册，调用处 `await controller.Commands.ExecuteAsync(command, cancellationToken)`。将令牌传给实际 IO 或在分段处理间检查它，取消与异常通过等待者返回。控制器解除绑定后，迟到的异步完成不会触发渲染。
- `EventBus.Subscribe<T>` 支持多个订阅者。只接受 struct 类型消息。同一发布中新增的订阅从下一次发布生效，退订立即生效，嵌套发布也遵循此规则。订阅者抛错时异常传递给发布者。零分配指标只针对预热后的同步 `Publish` 路径，订阅、异步指令、用户回调自身及 UI 重建另行测量。

## Studio 与技术接收

在 Unity 菜单选择 **Cubisc → Import Story Package**，选择完整的 .zip 或 .cubisc。先在系统临时目录核对版本、路径、清单、哈希、语言表、素材文件头、分镜与控制流。确认后才在 Unity 工程的 Temp 中整理文件，成功时整目录移入 `Assets/CubiscGenerated/<项目>/r00000001/` 并选中 `project.json`，其中编号取自修订 ID。取消不写 Assets。已有修订拒绝覆盖。Windows 保留名、路径和 Unity 特殊目录名不会作为落地目录直接使用，必要时改用稳定摘要。逻辑资产 ID 保留，物理文件重映射为 `assets/<sha256>.<扩展名>`。

0.6.0 的 .cubisc 与 .zip 共用 ZIP 结构，清单使用 `schemaVersion=4` 和 `minRuntime=4.0.0`。发行信息和主菜单保存在 `release.json`。接收端也允许 `schemaVersion=3` 且 `minRuntime` 不高于 3.4.0 的旧故事包，使用默认主菜单。

运行时也可以调用 `StoryTransfer.Import(zipPath, newDirectory)`，接收目录须尚未创建。返回的 `StoryProject` 已解析基础语言和分镜，媒体按相对路径存放。调用方负责保存工作区的 `project.json`。导出用 `StoryTransfer.Export(project, directory, zipPath)`，必须指定新文件名。同步 IO 可在后台执行，期间避免并发修改项目。

交接 v4 支持背景、立绘、界面皮肤、简体中文语言表、指令组、子图资产、分镜曲线和本工作区的媒体类型。限制为 10,000 个文件、总展开量 8 GiB、JSON 合计 32 MiB，并检查异常压缩比。清单摘要用于发现损坏，发送者身份仍需单独确认。接收后的文件仍需在目标平台执行素材转换、业务音频映射与打包。对外安装包后，建议在宿主 Assets 下保留 `Runtime/Transfer/link.xml` 中的 DTO 保留规则，并在 IL2CPP Player 验证反射读写。

## 复验入口

- **Cubisc → Tests → Dialogue** 检查自动阅读、回退改选、对白变体、变量更名、日志还原和多项目存档隔离。
- **Cubisc → Tests → Presentation** 检查背景取景和过渡、立绘排布、偏移、进退场、空白说话人、滚动、选项悬停与点击。

- **Cubisc → Tests → Framework** 调用 `Cubisc.Framework.Tests.FrameworkChecks.Run()`。检查作用域隔离、销毁顺序、循环依赖、重入事件、命令、异步取消、UI 切换。预热后对两名订阅者同步发布 100,000 次，以 `GC.GetAllocatedBytesForCurrentThread()` 测量当前线程，任何非零增量都会抛错。
- **Cubisc → Tests → Transfer** 使用独立临时工程生成测试故事和媒体，覆盖版本、指令组、子图实例、曲线、确定性导出、拒绝篡改、路径越界、取消接收和同名修订保护。
