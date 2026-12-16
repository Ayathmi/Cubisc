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
- **对话演出**　设置背景淡入和淡出，横排立绘并自动突显说话人。可以导入对话框和选项底图，预览及游戏共用自动播放、快进、快退与对话日志。
- **分镜与声音**　在多轨时间轴上剪辑图片、视频和声音，用关键帧和曲线调整画面。音乐、音效和 UI 声音分别支持排队与抢占。
- **工作区与预览**　导入素材时自动复制到项目目录，使用相对路径引用。可从任意节点或单条指令开始预览，导出前检查断开的路线和缺失的素材。

## 快速体验

拿到 Windows x64 发行包后，完整解压并启动 **Cubisc Studio.exe**。创作端可独立运行，无需安装 Unity。

1. 点「工作区」选择文件夹，打开首页的「选择分支」模板，点「创建案例副本」。
2. 按 <kbd>F5</kbd> 预览「旧灯塔」，按空格推进对白，选择「点灯」让船靠岸。按 <kbd>Esc</kbd> 返回画布。
3. 在「变量」中将「燃料」的初始值改为 `0`，重新预览。「点灯」需要至少一份燃料，这次只会出现「等待」。
4. 保存并校验项目，点击右上角的导出图标。故事 ZIP 会写入项目的 `exports/` 目录。

### 一条对白写出多个版本

在「变量」中新建字符串 `name` 和浮点数 `距离`，初值分别填 `阿夏` 和 `1.5`。把两个选项连到同一段落，在「对白 / 旁白」里写下 `我给{name}打个电话吧。`。

点「添加变体」，选择上一个节点的「出门去接她」，再加上「距离小于 1」的条件，填入 `好，带上伞。{name}离这里还有 {距离} 公里。`。让该选项将距离减去 1，预览时就会显示「好，带上伞。阿夏离这里还有 0.5 公里。」也可以只按变量或只按选项判断。多条规则命中时从上到下取第一条，都未命中时显示原台词。

### 为对白配上背景和立绘

在段落的指令列表中依次添加「设置背景」「排列立绘」和「对白 / 旁白」。将立绘角色名填入说话人栏即可自动突显。「附加间距」设为 0 时均分，负值让角色靠近。「界面」栏可导入对话框、选项和悬停图，调整尺寸、颜色和字号。背景默认淡入和淡出各 350 毫秒，可在「界面」调整，或在一条「设置背景」指令中单独指定。时长设为 0 立即切换。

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
| [Wwise 2026.1.5](https://www.audiokinetic.com/download/) | 通过 Audiokinetic Launcher 安装 Authoring 和 SDK（Build 9357），为本工程集成 Windows x64 版 Unity Integration（2026.1.5.4494）。Studio 编译时依赖 `AK.Wwise.Unity.API`。 |
| Wwise 工程与 SoundBank | 新建或关联本地 Wwise 工程，按本机环境核对 [WwiseSettings.xml](Assets/WwiseSettings.xml) 中的安装路径与工程路径。生成 Windows SoundBank，默认输出为 `Cubisc_WwiseProject/GeneratedSoundBanks/Windows/Init.bnk`。 |

编译完成后，打开 [Main.unity](Assets/CubiscEditor/Scenes/Main.unity) 并按 **Play**。运行 Studio 无需执行 HybridCLR 的 Install 或 Generate All。

<details>
<summary>声音试听与本地构建</summary>

- 未配置 Wwise 外部源事件时，Windows 可直接试听 PCM16 WAV。要通过 Wwise 播放完整文件，请按 [StudioAudio.cs](Assets/CubiscEditor/Audio/StudioAudio.cs) 中的事件和外部源名称生成 `Editor.bnk`。音量参数为 `SFXVolume`、`MusicVolume` 和 `UIVolume`，范围为 0 到 10。
- 构建 Windows 程序时，安装 Windows Build Support (IL2CPP)、MSVC C++ 工具链和 Windows SDK，切换到 Windows x64 / IL2CPP，选择 **Cubisc → Build → Windows Studio** 并指定空目录。
- 导出 Unity 运行包时，选择 **Cubisc → Build → Export Unity Package**，保存为 `.unitypackage`。

</details>

## 接入游戏工程

只接收剧情的游戏工程可以单独使用 [Cubisc 运行包](Assets/CubiscPackage/README.md)，无需安装 Studio 或 Wwise 集成。

1. 在目标工程准备 UniTask 2.5.11、UGUI 2.7.0（含 TextMeshPro）和 Newtonsoft Json 3.2.2。
2. 通过 **Assets → Import Package → Custom Package…** 导入 Cubisc 的 `.unitypackage`。本仓库已包含 [Assets/CubiscPackage](Assets/CubiscPackage)，无需重复导入。
3. 选择 **Cubisc → Import Story Package**，打开创作端导出的故事 ZIP。校验通过并确认后，内容会写入 `Assets/CubiscGenerated/`，供游戏侧加载。
4. 选中导入生成的 `project.json`，执行 **Cubisc → Create Dialogue Player**。按 Play 即可使用对话控制栏、普通存读档及快速存读档。游戏的音视频与分镜播放由宿主接入，详见[运行包文档](Assets/CubiscPackage/README.md)。
