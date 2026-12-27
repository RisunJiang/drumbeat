# DrumBeat 鼓点记录器

## 中文

敲键盘打拍子，把鼓点录下来、改好、再放出来听的小工具（Windows）。

**敲键**：空格 = 鼓，F = 小鼓，J = 镲，K = 锣。声音由程序合成，不需要任何音频文件。

### 下载和运行

点本页绿色 **Code** 按钮 → **Download ZIP**，解压后双击 `DrumBeat.exe` 就能用，不用安装任何东西。它用的是 Windows 自带的 .NET Framework 4.8（Windows 11 确定自带），所以 exe 只有约 28KB、启动很快。注意 exe 和旁边几个 `.dll` 文件要放在同一个文件夹里，不要只把 exe 单独拷走。

第一次运行 Windows 可能弹 SmartScreen“未知发布者”提示（因为 exe 没有代码签名），点“更多信息”→“仍要运行”即可。下载的 zip 先右键 → 属性 → 勾“解除锁定”再解压，一般就不会弹这个提示。

### 怎么用

- **两种模式**，看谱线上面那条大横幅：绿色【击鼓模式】敲键出鼓声；橙色【编辑模式】敲键是打字、不出声。点上方深色谱线区 = 击鼓模式，点下方编辑框 = 编辑模式，点任何按钮后自动回到击鼓模式。
- **录制**：点“开始录制”，敲第一个键开始计时，敲完点“停止”。谱子出现在下方文本框，状态栏显示估计的 BPM（每分钟拍数）。
- **播放**：点“播放”，鼓点圆点从右向左滚动，越过白色竖线时正好响，像太鼓达人。
- **保存和编辑**：点“保存谱子”存成 `.txt`（录制中直接保存也可以，会自动停录）。谱子就是普通文本，记事本能改；也可以直接改下方文本框，改完点播放。
- **量化**：点“量化到节拍”，把敲得不准的鼓点吸附到节拍网格上。
- **和 MP3 比对**：先录好或打开一段谱子，再点“选 MP3 比对节奏”选一首歌。程序独立测出 MP3 的 BPM 与谱子比较：相差 <2% 判“一致”，<5% 判“接近”，否则“不一致”；双倍速/半速按同一脉搏折算（比如你每两拍敲一下，测出的歌速正好是你谱子的 2 倍，也算一致）。分析在后台进行，界面不会卡住。

### 谱子格式

每行一个鼓点：`间隔毫秒 轨道名`。间隔指距上一个鼓点的时间，改某一行，后面的鼓点整体平移；删行删鼓点，加行加鼓点；同时敲的两个鼓点，第二个间隔写 0。轨道名：`drum` 鼓、`snare` 小鼓、`cymbal` 镲、`gong` 锣。仓库里有 `示例谱子.txt` 可以打开试播。旧版记绝对时间的谱子也能打开，保存时自动转成间隔格式。

### 从源码构建

源码在 `src/`（单个 `Program.cs`，C# WinForms）。装有 .NET SDK 时运行 `dotnet build src/DrumBeat.csproj -c Release`。MP3 解码用了 [NAudio](https://github.com/naudio/NAudio)（MIT 许可），仓库根目录的几个 `.dll` 是它的运行库。

---

## English

A tiny Windows tool for tapping rhythms on your keyboard: record the beats, edit them, and play them back.

**Keys**: Space = drum, F = snare, J = cymbal, K = gong. All sounds are synthesized in code; no audio files needed.

### Download and run

Click the green **Code** button → **Download ZIP**, unzip, and double-click `DrumBeat.exe`. Nothing to install: it uses the .NET Framework 4.8 that ships with Windows (certainly included in Windows 11), so the exe is only about 28 KB and starts instantly. Keep the exe together with the `.dll` files next to it; do not copy the exe alone.

On first run Windows SmartScreen may warn about an unknown publisher (the exe is not code-signed). Click "More info" → "Run anyway". Unblocking the downloaded zip first (right-click → Properties → check "Unblock") usually avoids the prompt.

### How to use

- **Two modes**, shown by the big banner above the staff: green = drumming mode (keys make drum sounds), orange = edit mode (keys type text, no sound). Click the dark staff area for drumming mode, the text box below for edit mode; clicking any button returns to drumming mode.
- **Record**: click "开始录制" (Start recording); timing starts at your first keypress. Click "停止" (Stop) when done. The score appears in the text box below, with the estimated BPM in the status bar.
- **Play**: click "播放" (Play). Beat dots scroll right-to-left and sound exactly as they cross the white line, Taiko-style.
- **Save and edit**: "保存谱子" (Save score) writes a plain `.txt` file (saving mid-recording is fine; it stops the recording first). Edit it in Notepad, or edit the text box directly and press Play.
- **Quantize**: "量化到节拍" snaps loosely tapped beats onto the beat grid.
- **Compare with an MP3**: record or open a score, then click "选 MP3 比对节奏" (Pick an MP3 to compare) and choose a song. The program measures the MP3's BPM independently and compares: within 2% = "一致" (match), within 5% = "接近" (close), otherwise "不一致" (no match). Double/half tempo counts as the same pulse (tap every other beat and the song measures exactly twice your score's BPM — that still counts as a match). Analysis runs in the background; the UI stays responsive.

### Score format

One beat per line: `interval_ms track`. The interval is the time since the previous beat, so editing one line shifts everything after it; delete a line to delete a beat, add a line to add one; simultaneous beats use interval `0` for the second. Tracks: `drum`, `snare`, `cymbal`, `gong`. See `示例谱子.txt` (sample score) in this repo. Old-format scores with absolute times still open and are converted on save.

### Build from source

Source is in `src/` (a single `Program.cs`, C# WinForms). With the .NET SDK installed: `dotnet build src/DrumBeat.csproj -c Release`. MP3 decoding uses [NAudio](https://github.com/naudio/NAudio) (MIT license); the `.dll` files in the repo root are its runtime libraries.
