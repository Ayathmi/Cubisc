<h1 align="center">
  <img src="docs/images/cubisc.svg" alt="Cubisc · Visual Novel Editor for Unity" width="100%">
</h1>

<p align="center">
  <a href="#快速体验">快速体验</a> ·
  <a href="#从源码运行">从源码运行</a> ·
  <a href="#接入游戏工程">接入游戏工程</a> ·
  <a href="Assets/CubiscPackage/README.md">运行包文档</a>
</p>

**Cubisc** 是一款面向文字冒险游戏（ADV）团队的可视化剧情编辑器。文案和美术可以在 Windows 上编写分支、制作分镜、预览演出，再将剧情 JSON 和素材一起导出为 ZIP，交给程序在 Unity 中接入游戏。

## 功能

- **剧情画布**　用节点连接对白、选择和结局。用变量控制选项是否出现，把重复使用的路线保存为子图资产。
- **对话演出**　设置背景淡入和淡出，调整立绘位置、配置入场和退场动画并自动突显说话人。可以导入对话框和选项底图，预览及游戏共用自动播放、快进、快退与对话日志。
- **分镜与声音**　在多轨时间轴上剪辑图片、视频和声音，用关键帧和曲线调整画面。音乐、音效和 UI 声音分别支持排队与抢占。
- **工作区与预览**　导入素材时自动复制到项目目录，使用相对路径引用。可从任意节点或单条指令开始预览，导出前检查断开的路线和缺失的素材。

## 快速体验

拿到 Windows x64 发行包后，完整解压并启动 **Cubisc Studio.exe**。创作端可独立运行，无需安装 Unity。

1. 点「工作区」选择文件夹，打开首页「教学案例」中的「选择分支」，点「创建案例副本」。
2. 按 <kbd>F5</kbd> 预览「旧灯塔」，按空格推进对白，选择「点灯」让船靠岸。按 <kbd>Esc</kbd> 返回画布。
3. 在「变量」中将「燃料」的初始值改为 `0`，重新预览。「点灯」需要至少一份燃料，这次只会出现「等待」。
4. 保存并校验项目，点击右上角的导出图标。故事 ZIP 会写入项目的 `exports/` 目录。

画布上选中节点、子图或一组节点，用 <kbd>Ctrl+C</kbd> 复制，<kbd>Ctrl+V</kbd> 粘贴，<kbd>Ctrl+X</kbd> 剪切，<kbd>Ctrl+D</kbd> 直接创建副本。可在同一项目的不同子图间粘贴。首页删除项目会同时清除项目目录中的导入副本和导出文件，请先备份。

编辑时用 <kbd>Ctrl+S</kbd> 保存。导出前会保存当前项目。返回主页或退出程序时，若有未保存的修改，可以选择保存、放弃或取消离开。「故事开始」只有输出端口。

### 全局变量和子图局部变量

主图中新建的变量对全项目可见。在子图中可选「局部」，适合给不同实例各自记录次数或分数。局部变量只在所属子图内可用，重复进入同一实例会保留上次的值。变量选择页可按名称、类型、初值或 ID 搜索。

「界面」中的「选项节点标题」决定是否在选项上方显示节点名称。单个选择分支可以在「节点信息」中选择「跟随全局」「显示」或「隐藏」。

### 一条对白写出多个版本

在「变量」中新建字符串 `name` 和浮点数 `距离`，初值分别填 `阿夏` 和 `1.5`。把两个选项连到同一段落，在「对白 / 旁白」里写下 `我给{name}打个电话吧。`。

点「添加变体」，选择上一个节点的「出门去接她」，再加上「距离小于 1」的条件，填入 `好，带上伞。{name}离这里还有 {距离} 公里。`。让该选项将距离减去 1，预览时就会显示「好，带上伞。阿夏离这里还有 0.5 公里。」也可以只按变量或只按选项判断。多条规则命中时从上到下取第一条，都未命中时显示原台词。

正文支持 TMP 富文本，如 `<color=#6BE1DF><b>雨停了</b></color>`。点击对白旁的「?」查看示例。对话逐字出现，点击一次补全当前句，再次点击推进。

### 为对白配上背景和立绘

在段落的指令列表中依次添加「设置背景」「排列立绘」和「对白 / 旁白」。将立绘角色名填入说话人栏即可自动突显，留空则只显示正文。「附加间距」设为 0 时均分，负值让角色靠近。每张立绘可单独调整 Y 偏移、入场和退场动画。用「排列预览」试播，下一条「排列立绘」移除角色时会使用该角色的退场设置。

在「排列立绘」后插入「立绘动画」，选中角色并设置时长。可以让角色蹦跳、摇晃倒地、站起、左倾、右倾、恢复或翻转，翻转中途还能切换立绘。指令与后续对白并行，想等动作结束再说话时，插入同样时长的「等待」。角色切换焦点时，位置和亮度平滑过渡。

「界面」栏可导入对话框、选项和悬停图，调整尺寸、颜色和字号。背景默认淡入和淡出各 350 毫秒，可在「界面」调整，或在一条「设置背景」指令中单独指定。时长设为 0 立即切换。

### 展示或隐藏 CG

「展示CG」从缩略图中选图并设置入场，「隐藏CG」单独设置退场。可用棋盘溶解、画笔擦除、黑场或白场淡入淡出、径向擦除、水平或垂直线性擦除。动效与对白可以同时播放。想让画面停留时，插入「等待」，按秒填写，如 `1.25`。

## 从源码运行

使用 Windows 和 **Unity 6000.7.0f1**。界面位图由 [Git LFS](https://git-lfs.com/) 管理，克隆前请先安装。

```sh
git lfs install
git clone https://github.com/Ayathmi/Cubisc.git
cd Cubisc
git lfs pull
```

用 Unity Hub 打开仓库根目录。Unity 会依据 [包清单](Packages/manifest.json) 和 [锁文件](Packages/packages-lock.json) 恢复 UGUI、Input System、Localization、Newtonsoft Json、YooAsset 和 HybridCLR 等依赖。首次解析需要能访问 Unity Registry、GitHub 和 OpenUPM。

[.gitignore](.gitignore) 排除了本地插件、Wwise 工程和生成的声音库。**首次配置时需手动补齐以下依赖。**

| 依赖 | 安装与配置 |
| --- | --- |
| [UniTask 2.5.11](https://github.com/Cysharp/UniTask/releases/tag/2.5.11) | 在 Unity 中通过 **Assets → Import Package → Custom Package…** 导入 UniTask 的 `.unitypackage`，确认 `Assets/Plugins/UniTask` 下有 `UniTask` 程序集。 |
| TMP Essential Resources | 选择 **Window → TextMeshPro → Import TMP Essential Resources**。UGUI 已提供 TMP 代码，字体资源与着色器需单独导入。 |

编译完成后，打开 [Main.unity](Assets/CubiscEditor/Scenes/Main.unity) 并按 **Play**。运行 Studio 无需执行 HybridCLR 的 Install 或 Generate All。

<details>
<summary>声音试听与本地构建</summary>

- Studio 始终通过 Unity Audio 试听 WAV、MP3、Ogg Vorbis。请在 **Project Settings → Audio** 中启用 Unity Audio。FLAC 请先转换。
- 构建 Windows 程序时，安装 Windows Build Support (IL2CPP)、MSVC C++ 工具链和 Windows SDK，切换到 Windows x64 / IL2CPP，选择 **Cubisc → Build → Windows Studio** 并指定空目录。
- 导出 Unity 运行包时，选择 **Cubisc → Build → Export Unity Package**，保存为 `.unitypackage`。

</details>

## 接入游戏工程

只接收剧情的游戏工程可以单独使用 [Cubisc 运行包](Assets/CubiscPackage/README.md)，无需安装 Studio 或 Wwise 集成。

1. 在目标工程准备 UniTask 2.5.11、UGUI 2.7.0（含 TextMeshPro）和 Newtonsoft Json 3.2.2。保留内置 Audio、Video 模块，并导入 TMP Essential Resources。
2. 通过 **Assets → Import Package → Custom Package…** 导入 Cubisc 的 `.unitypackage`。本仓库已包含 [Assets/CubiscPackage](Assets/CubiscPackage)，无需重复导入。
3. 选择 **Cubisc → Import Story Package**，打开创作端导出的故事 ZIP。校验通过并确认后，内容会写入 `Assets/CubiscGenerated/`，供游戏侧加载。
4. 选中导入生成的 `project.json`，执行 **Cubisc → Create Dialogue Player**。按 Play 即可使用对话控制栏、普通存读档及快速存读档。向导自动绑定素材，添加所需的声音、视频和分镜播放器。

### 声音与视频

游戏默认使用 **Unity Audio**。在 **Edit → Project Settings → Cubisc** 选择音频后端及三路初始音量。选用 Wwise 时，先安装 Wwise 2026 Unity Integration，为各构建目标启用 **Enable Wwise bridge**，配置事件映射与 RTPC，并在游戏中初始化 Wwise、加载 SoundBank。详见[音频接入](Assets/CubiscPackage/Audio.md)。

Studio 和游戏共用 [Unity VideoPlayer](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/Video.VideoPlayer.html)。独立视频可带原声，分镜视频请另铺音轨。背景、CG 和默认 100% 分镜图片均等比居中铺满，视频则保留完整画面。按[目标平台的视频兼容性](https://docs.unity3d.com/6000.0/Documentation/Manual/VideoSources-FileCompatibility.html)准备素材，Windows 和 Android 可先用 MP4 / H.264，Linux 推荐 WebM / VP8 + Vorbis。发布前请在目标设备上试播。内置解码满足上述流程，发行包未捆绑 FFmpeg，可省去额外的原生库和[按构建配置处理许可](https://www.ffmpeg.org/legal.html)的工作。
