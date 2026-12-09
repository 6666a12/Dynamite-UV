# 谱面 v3：积分流速与 Note 运动

v3 是独立谱面版本。v2.0／v2.1 的解释、保存和成绩身份仍见 [v2 规格](chart-format-v2.md)与 [v2.1 补充](chart-format-v2.1.md)；不提供双向转换。三轨、精确小节、BPM、判定窗、计分、Hold/Mixer 的判定事件与媒体路径规则沿用原合同，本文列出 v3 的变化。机器合同见 [v3 Schema](../schemas/chart-format-v3/)。

## 文件与关键帧

- `meta.json` 和每张差分都写 `"formatVersion": 3`；不写 `formatMinor`，同包不混装 v2 差分。各自仍用 `dynamite-uv-pack`、`dynamite-uv-chart` 标识类别。未知版本拒绝，不降级猜测。
- 差分的 `scrollSpeeds` 仍用绝对、精确 BarTime，空数组等同常量 `1`，非空第一项在第 0 小节。全局及单 Note 速度轨允许正数、零及负数；**显式写入值须为 0 或绝对值至少 `0.001`，且为 `0.001` 的整数倍**，绝对值上限仍为 64。连续曲线仍可在反向时穿过零；精度规则针对关键帧与 Scroll 事件的写入值。这是全局与单 Note 的分别约束，不是把二者相乘后再钳回范围。
- 父 Note 可写 `speedKeys` 和 `positionKeys`；Hold/Mixer 的头另可写 `headPositionKeys`，各作者路径节点可写自己的 `positionKeys`。无轨分别等于恒 `1`（速度）和恒 `0`（位置偏移）。v3 不接受 `scrollSpeedMultiplier`；恒定差速可写单关键帧。一个头与其完整路径只用头的速度轨。
- 每项 `offset` 用 `{ "numerator": -1, "denominator": 4 }` 表示**相对锚点的 −1/4 小节**。分子可带符号，分母为正，二者是约分后的 JSON 安全整数；零写 `0/1`。父轨相对头，节点轨相对该节点。关键帧严格递增，区间前后保持首／末值。普通位置轨及独立头／节点位置轨不能在对应判定点后写键；整条的位置轨可覆盖从入场到尾点。速度轨允许命中后的键。
- `curveToNext` 省略为 `linear`。`hold` 是阶跃，只在后一个键的准确时刻取新值；尾键不许写出向曲线。支持 v2 常用 Quad、Cubic、Sine 的 In／Out／InOut 及 `custom` 与 `customExpr`；不接受 `smooth` 作为关键帧曲线。原始 Hold/Mixer 形状轨上的 `smooth` 和 v2.1 自定义段仍有原义。

例如一颗 Tap 最后从中心 `1` 移到 `2`，同时按自己的速度倍率反向入场：

```json
{
  "id": "tap-in",
  "type": "tap",
  "time": { "bar": 4, "numerator": 0, "denominator": 1 },
  "center": 2,
  "width": 1,
  "speedKeys": [{ "offset": { "numerator": 0, "denominator": 1 }, "value": -1 }],
  "positionKeys": [
    { "offset": { "numerator": -1, "denominator": 4 }, "value": -1, "curveToNext": "easeInOutSine" },
    { "offset": { "numerator": 0, "denominator": 1 }, "value": 0 }
  ]
}
```

## 有符号积分、裁切和结算

```text
有效流速(note, u) = 全局 Scroll(u) × 该 Note 的 speedKeys(u)
有符号法向距离(t, p) = 基础像素速度 × 玩家落速 × ∫[t,p] 有效流速(note, u) du
```

`t` 是当前歌曲时刻，`p` 是所画点的谱面时刻。音频偏移和 BPM 把作者拍点映射到秒；玩家校准只在宿主的判定时钟上施加一次，绘制与输入使用同一时间口径。侧轨缩放仍由舞台几何承担。积分在曲线与 BPM 边界分段并保存累计值，不逐帧累加：硬切改速度而不改位置，零速冻结法向距离但不会冻结歌曲或沿线动画。全局为零时，逐 Note 倍率不能让该 Note 绕过全局冻结。

**v3 Hold 的显示以头拍分两个阶段。** 头拍之前，头的位置仍按有符号积分移动，整条长度固定为「头拍到尾拍」积分的非负部分。头拍一到，头位于判定线上，条长改用「当前时刻到尾拍」积分的非负部分；负速使条身伸长，正速使它缩短，零速不改长度。剩余路径按音频秒比例铺在这段长度上，横向形状仍按作者曲线与位置轨求值。头下方不会生成折返段；整条仍裁掉判定线外侧，不加提示。4 秒头、5 秒由 `−1` 切到 `+1`、7 秒尾的样谱：到头前固定长 `1`，4 秒头到线，4→5 秒从 `1` 伸到 `2`，5→7 秒收至 `0`。

其它类型（含 Mixer）仍逐点使用有符号几何，再裁判定线外侧。显示阶段以谱面时间为准，不随早按或晚按改变。裁切、长度归零、折返和提前过线不触发 Miss；各类型仍按原窗口和接触规则结算，落判后不会重新进入判定。

## 沿判定线的位置与实际接触

普通 Note 的中心是作者 `center` 加当时的位置轨；早判按输入时刻取位置，晚判保持最后的命中位置。持续音符的某一点分两种时间：`t` 是采样偏移轨的当前歌曲时刻，`p` 是该条身点所在的谱面拍。中心为：原始路径在 `p` 的中心 + 整体轨在 `t` 的偏移 + 相邻节点各在 `t` 的偏移按 `p` 的线性权重混合。节点和整体的偏移可以叠加。原路径宽度、轨道和判定拍不变，基础轨的曲线不会重新套到偏移上。

持续接触使用同一组合，取当前在判定线上的路径位置。新轨产生的帧内穿越在关键帧、基础曲线分界与接触边界处分段；判定不从可见像素或帧尾位置反推。Hold 仍按原规则冻结失触宽限，Mixer 仍按原有小节宽限及 tick 判断。

## 数值、工具与发布边界

新轨的 `linear` 和 `hold` 各占一个区间，非线性内置缓动固定在 256 个等长二等分区间上取样；自定义公式用与 v2.1 相同的认证折线。运行时用这条折线；合并速度轨与 BPM 边界后，每个开区间的两条速度轨都是一次函数，其乘积按二次式积分。每条局部轨最多 128 键，整张最多 65,536 个局部键，最多 4,096 个全局事件；全局、局部和组合积分还共用 262,144 个编译项的预算。轨道不接受非有限或运行时精度坍缩的区间。所有时间事件及锚定后的关键帧须保持在 ±10⁹ 音频秒内；中心、宽度、各位置轨及组合后轨内边界须落在 ±10¹⁵ 轨单位内（常用创作区仍是 `[0,5]`，越界不截断）。自定义公式仍受单表达式和整谱工作量限制。

v3 使用 `dynamite-uv-ruleset-3.0` 与 `gameplay-v1` 的 JCS/SHA-256；全局 Scroll、所有速度/位置轨、音频和基础路径参与身份，默认常量轨归一化。v2 的投影不变。命令行预检和摘要：

```powershell
python -B tools/generate_v3_polarity_lab.py
dotnet run --project tools/chart-tool -- validate-v3 client/testdata/packs/v3-polarity-lab
dotnet run --project tools/chart-tool -- digest client/testdata/packs/v3-polarity-lab --chart motion-test
```

[原创样谱生成器](../tools/generate_v3_polarity_lab.py)只写 Git 忽略的 `client/testdata/`，不输入原版素材。开发版／Internal 进入 **PLAY → 搜索 `V3 Polarity Lab` → NORMAL 5 → START**。普通手打建议先关闭 AUTO、BLEED 和 Hardcore；可以先用 AUTO 观察 4–7 秒反向 Hold、10.5–11.5 秒停速、13 秒同拍正反差速、14.5 秒横移及 16–18 秒叠加位移的 Hold。线下看不见是规则，不是样谱损坏。v3 的本地开发不开放 Public 或商店准入；当前不接 Storyboard 或制谱视频导出。
