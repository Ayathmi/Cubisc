# Cubisc.Motion

UGUI 与 TextMeshPro 共用的主线程补间引擎。程序集引用 `Cubisc.Motion`，使用 `using Cubisc.Motion;`。包依赖 Unity UGUI 及其 TextMeshPro 程序集，不需要另外安装补间库。

## 接入工作台

```csharp
using Cubisc.Motion;
using UnityEngine;

public sealed class Card : MonoBehaviour
{
    public RectTransform Body;
    public CanvasGroup Opacity;

    void Awake() => Tween.Prepare(1024);

    public void Show()
    {
        Body.anchoredPosition = new Vector2(0, -16);
        Opacity.alpha = 0;
        Tween.Move(Body, Vector2.zero, .22f, Ease.OutCubic);
        Tween.Fade(Opacity, 1, .16f).Delay(.04f);
    }

    void OnDisable()
    {
        Tween.Kill(Body);
        Tween.Kill(Opacity);
    }
}
```

- 首次使用自动创建一个跨场景驱动器。默认容量 1024，在开始动画前可以调用 `Tween.Prepare` 指定容量。容量固定，超过容量会抛出异常。空闲时可显式扩容。
- 对同一组件的同一属性再次调用会从当前值平滑接管。颜色和透明度互斥。位置、局部位置和锚定位置互斥。独立通道可并行。
- 默认使用未缩放时间。链式调用 `.Scaled()` 跟随游戏时间。时长和延时以秒计。`.Loops(4, true)` 执行四个正反交替的单程，最终回到起点。`.Loops(-1)` 持续循环。零时长在延时到达后的首次更新完成。
- 值类型 `TweenHandle` 支持 `Pause`、`Resume`、`Speed`、`Seek`、`IsActive`、`IsPaused` 和 `Elapsed`。定位时间包含初始延时，定位本身不会触发完成回调。`Complete()` 写入终值并调用完成回调，`Kill()` 只取消。旧句柄不会操作已复用的槽位。
- `OnComplete(Action)` 设置单个回调。回调运行前已归还槽位，可以发起下一段动画。新动画从下一次 Tick 开始。`Tween.Timer(seconds, callback, owner)` 可排定分段调用。用户回调抛出异常时当前槽位已经释放，异常向调用方传播。
- 销毁目标后引擎在下一次 Tick 释放槽位。停用物体或放回对象池时主动调用 `Tween.Kill(component)`。传入 GameObject 时清理该物体上的组件，子物体分别处理。`Tween.KillAll()` 清空整个共享池。只需局部动画时避免全局清空。
- 缓动包括 Linear 以及二次到五次多项式、Sine、Expo、Circ、Back、Elastic、Bounce 共 31 种。可以用 `Easing.Sample(ease, t)` 对归一化时间独立求值。
- 除示例外还提供 `Size`、`Pivot`、`AnchorMin`、`AnchorMax`、`Position`、`LocalPosition`、`Scale`、`Rotate`、`RotateBy`、`Color`、`Fill`、`Value` 和 `Scroll`。旋转为局部欧拉角，`RotateBy` 可表达多圈旋转。布局系统控制的属性应动画其子容器。

## TextMeshPro

同一组方法适用于 TextMeshProUGUI、TextMeshPro 和 TMP_InputField 的 textComponent。文本组件需由宿主项目配置支持目标字符的字体与材质，中文项目应预先准备中文字库及回退字体。

```csharp
// label 是 TMP_Text。按排版后的字符逐个显示，保留富文本标签和内联精灵。
Tween.Text(label, "发现 <b>3</b> 条新线索", .85f);
Tween.Fade(label, 1, .15f);

// score 和 time 是不同的 TMP_Text。
Tween.Counter(score, 0, 120, .6f);
Tween.Number(time, "{0:0.00} s", 0, 1.5f, 1.5f);
```

- 可补间顶点色、透明度、面色、描边色、描边宽度、辉光色、字号、字符／单词／行／段间距、边距和最大可见字符数。材质能力取决于所选 TMP 着色器。自动字号和布局可能覆盖设置值。同一标签的逐字显示与数字滚动共用内容。
- `Text` 一次性设置完整文本，使用 TMP 解析后的字符数驱动显示，避免逐帧截取子串。`VisibleCharacters` 在当前内容上调整显示数量。`Counter` 使用预先分配的字符缓冲区，支持完整有符号 32 位整数。小数和单位使用 `Number` 及 TMP 原生格式。
- 单字动画按 TMP 的 `characterInfo` 索引设置。标点、空格和换行可能占用索引，跳过不可见字形。支持富文本、回退字体和多个材质的四边形。按字叠加的颜色为相乘色，保留标签色及顶点渐变。变换从当前排版的原始顶点重新计算，避免重复定位造成漂移。切换台词前用 `ResetAll()` 清空旧姿态。

```csharp
var letters = Tween.Glyphs(label, 256);   // 视图初始化时为预计最长文本预留
letters.ResetAll();
label.ForceMeshUpdate();
int n = Mathf.Min(letters.CharacterCount, letters.Capacity);
for (int i = 0; i < n; i++)
{
    if (!label.textInfo.characterInfo[i].isVisible) continue;
    var pose = GlyphPose.Identity;
    pose.Alpha = 0;
    pose.Offset = new Vector3(0, -8, 0);
    letters[i] = pose;
    letters.Move(i, Vector3.zero, .18f).Delay(.025f * i);
    letters.Fade(i, 1, .12f).Delay(.025f * i);
}
```

`TweenGlyphs` 还支持 `Rotate`、`Scale`、`Color`、`Shear`。同一字形的独立通道在一帧内合并，正常排序时每个对象每次 LateUpdate 最多上传一次顶点和颜色。反向排序需要由 TMP 重新生成网格。扩容使用更大的容量再次调用 `Tween.Glyphs`。

## 自定义时钟与分配测量

`new TweenPool(capacity)` 可在脚本中独立调度标量、Vector4 和定时器。仅自动驱动 `Tween.Shared`。独立池由调用者执行 `Tick(seconds)` 或 `Tick(scaledDelta, unscaledDelta)`。自定义写入方法使用预先缓存的委托，以免每帧创建闭包。通用写入委托允许同一 owner 上多个任务同时运行，冲突由调用者通过句柄取消。

在 Unity 编辑器以 `Cubisc.Motion.Tests.MotionChecks.Run()` 校验时钟、取消、回调重入、槽位复用、曲线端点和 TMP 多材质顶点变换。该测试预热后测量 100,000 次创建、200,000 次 Tick 和 100,000 次回调，要求 `GC.GetAllocatedBytesForCurrentThread()` 差值为 0。编辑模式的 `RunUi()` 单独测量 10,000 次隐藏组件属性写入。

零分配范围是预热后的固定池调度、求值及回收。创建驱动器、预留缓冲区、字体和材质首次实例化、TMP 编辑器中的字符串镜像、外部回调、排版重建及动态图集扩容应另外分析。发布前在目标设备上复测真实界面和字体。
