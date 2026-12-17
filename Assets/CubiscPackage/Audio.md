# Cubisc 音频接入

**Studio 固定使用 Unity Audio，游戏默认使用 Unity Audio。** 游戏项目可在 **Edit → Project Settings → Cubisc** 切换到 Wwise，设置 SFX、Music、UI 的初始音量。三路均为 0 到 10 的整数，默认 5。首次修改会生成 `Assets/CubiscSettings/Resources/CubiscProjectSettings.asset`，请和对应的 `.meta` 一起纳入宿主项目的版本控制。

## Unity Audio

1. 启用 Unity 的 Audio 模块。如果 **Project Settings → Audio** 勾选了 **Disable Unity Audio**，可在 Cubisc 设置页点击 **Enable Unity Audio**。
2. 从 **Cubisc → Import Story Package** 导入故事，选中生成的 `project.json` 后执行 **Cubisc → Create Dialogue Player**。创建工具按资产 ID 为 `GameAudio` 绑定 `AudioClip`。场景保留一个有效的 `AudioListener`。缺少监听器时，播放器会在首次播放时补上一个。
3. 检查每种目标平台的 AudioClip 导入设置。Studio 使用 [UnityWebRequestMultimedia.GetAudioClip](https://docs.unity3d.com/cn/6000.0/ScriptReference/Networking.UnityWebRequestMultimedia.GetAudioClip.html) 读取工作区里的 WAV、MP3 和 Ogg Vorbis，支持剪辑入点、时长和淡化。FLAC 可随故事传递，需转换为 WAV 或 Ogg Vorbis 才能在 Studio 试听。分镜精确修剪建议使用 PCM WAV，并在游戏侧选择解压加载。

Studio 的混音档位保存在独立的本地偏好中。游戏无需安装 Wwise 即可使用 Unity Audio。

## Wwise 2026

1. 在游戏工程安装 Wwise Unity 集成及目标平台支持。选择 **Project Settings → Cubisc → Audio backend → Wwise**，点击 **Enable Wwise bridge**，等待重新编译。该按钮为当前构建目标组加入 `CUBISC_WWISE`。Windows 和 Linux 同属 Standalone，Android 需单独启用。保持 `Runtime/WwiseBridge.cs` 在随包导入的位置，使其由 Unity 的默认程序集编译。
2. 在 **Event bindings** 逐项填写故事 `project.json` 的 `assets[].id` 和对应的 Wwise Event 名称。比如把资产 ID `aud_door` 绑定到事件 `Play_Door`。每个 ID 填写一次。没有映射时会直接使用资产 ID 作为事件名。
3. 把事件所在的 SoundBank 加入游戏加载流程。场景应先完成 Wwise 初始化、监听器注册、Init 和内容 SoundBank 加载，再开始剧情。只有 Init.bnk 时还需要创建并生成实际播放事件及对应媒体。Studio 导出的音频原件可供 Wwise Authoring 导入，运行时按事件名播放。
4. 在 Wwise Authoring 中给各通道配置独立的总线。默认三个全局 RTPC 为 `SFXVolume`、`MusicVolume`、`UIVolume`，参数范围为 0 到 10。可在设置页改名，留空表示该路音量交由 Wwise 管理。使用全局 RTPC 时，同一总线上的其他声音也会受到分镜淡化影响。分镜音频使用事件定位，事件本身需支持 Seek。零长度表示播放到自然结束，按时长淡出的片段须给出明确长度。
5. 切回 Unity Audio 后，在曾启用桥接的每个目标组点击 **Remove Wwise bridge**，随后可移除 Wwise 集成。若已移除 SDK 导致编译失败，在 **Project Settings → Player → Scripting Define Symbols** 移除该目标组的 `CUBISC_WWISE`。

## 自定义宿主

在主线程为 `GameAudio` 调用 `Configure(string[] ids, AudioClip[] clips)`。两个数组按相同索引配对，ID 唯一。Wwise 路径允许对应剪辑为空。宿主使用下列 API 时需引用 `Cubisc.Audio` 与 `UniTask`。

```csharp
audio.SetVolume(AudioLane.Music, 7);
var result = await audio.Play("aud_theme", "Music", "Preempt", "Started",
    fadeMs: 200, token: cancellationToken, startMs: 500, durationMs: 3000,
    fadeInMs: 150, fadeOutMs: 250);
if (result == AudioResult.Failed) Debug.LogWarning(audio.LastError);
```

- 每路独立播放一个声音并容纳 64 个待播请求。队列已满时后续提交等待空位，等待提交者达到 64 个后返回 `Busy`。
- `Queue` 按顺序播放。`Preempt` 中断当前声音，可用 `fadeMs` 淡出，已排队请求继续保留。`Accepted` 等待入队，`Started` 等待解码并发起播放，`Ended` 等待播放结束。循环播放的事件需由剧情显式中断，避免无限等待。
- `Pause(true)` 暂停，`Pause(false)` 继续。用 `Stop("Music")` 或 `StopAll()` 停止并清空队列。取消令牌在入队后继续生效。
