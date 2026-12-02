# 格线拳击

单人靶场可以选择港区夜市屋顶或校园广场，场内使用固定训练靶。

[主菜单背景](Assets/Training/Art/CampusMenuBackdrop.png)用内置 ImageGen 参考校园照片重绘。画面以黄昏中的白色环顶、弧形露台和玻璃立面为主体，左侧留给菜单按钮。

[校园广场](Assets/Training/Art/CampusPlaza.png)用内置 ImageGen 参考主菜单建筑和夜市屋顶的侧视构图绘制，保留环顶和弧形露台，前景是开阔平地。

选角画面提供 [肥油先生](Assets/Training/Art/PhotoFighter/PhotoFighter.asset)、[XYY](Assets/Training/Art/ALan/ALan.asset) 和九个待填角色空位。肥油先生使用真人头像，走路循环有五帧。待机、走路和基础拳法来自 [角色原始帧表](ArtSource/PhotoFighter.png) 和 [过步帧](ArtSource/PhotoFighter-WalkTransition.png)。[补充帧表](ArtSource/PhotoFighter-ArcadeMoves.png) 提供蹲防、踢技、蹲拳、上勾拳和空中攻击的专用姿势。

XYY 使用内置 ImageGen 从照片制作的[透明人物抠图](ArtSource/ALan-Cutout.png)作为头像素材。待机时双拳松松抬在胸腹前，手肘放低，防守时下意识抬掌。走路步幅较短，出拳时身体略微前倾。站姿踢击参考足球的地滚球和抽射，跳踢参考凌空抽射，摆腿和收势幅度较小。扫腿和回旋踢沿用武术动作。动作帧为 96 × 80 px，使用统一脚底基准和 30 PPU。

## 启动

在 Unity Hub 中打开 `Webbox` 工程（Unity **6000.6.5f1**），打开 `Assets/Scenes/SampleScene.unity` 并点击 **Play**。主菜单点击 **靶场** 或按回车，先选地图，再选角色。点击地图卡片或角色头像，也可以用左右方向键 / **A / D** 选择，按回车确认。如果键盘没有响应，先点击 **Game** 视图。

对局中按 **Esc** 打开菜单，点击按钮或用 **↑ / ↓** 和 **Enter** 选择。**设置**里可以开关判定框。单人靶场和本地双人会暂停，可选择**返回主菜单**，也可再按 **Esc** 继续对局。

| 键位 | 操作 |
|---|---|
| A / D | 左右移动 |
| W / S | 跳跃 / 下蹲 |
| J / L | 左拳 / 右拳 |
| I / K | 上踢 / 下踢 |
| Space / S + Space | 站防 / 蹲防 |
| R / H | 重置 / 显示判定框 |
| G / T（靶场） | 切换靶子防御 / 让靶子依次尝试中段、下段、过顶 |

| 出招状态 | J 左拳 | L 右拳 | K 下踢 | I 上踢 |
|---|---|---|---|---|
| 站立 | 低拳 | 高拳 | 低踢 | 高踢 |
| 按前 | 低拳，贴身可投 | 高拳 | 低踢 | 高踢 |
| 按后 | 低拳 | 高拳 | 扫腿 | 回旋踢 |
| 下蹲（含斜下） | 蹲拳 | 上勾拳 | 蹲姿低踢 | 蹲姿高踢 |
| 跳起后 | 跳拳 | 跳拳 | 跳踢 | 跳踢 |

拳手在地面自动面向对手，换边后前和后的 A / D 对应关系会反转。贴身按前 + J 可投站立对手，目标在蹲姿或空中时出低拳。

XYY 的抱腰锁在正面贴近站立对手时使用。P1 按住朝对手的 **A / D** 方向，再同时按 **J + L**。本地 P2 按住朝对手的 **← / →** 方向，再同时按 **7 + 8**。绕到对手身后时继续按住起手的三颗键来维持锁定，松开任意一颗就解锁并停止扣血。被锁住的玩家连按自己的跳跃键 3 次即可挣脱（P1 用 **W**，本地 P2 用 **↑**）。靶场按 **T** 可以模拟训练靶挣脱。

站防能挡中段和过顶，蹲防能挡中段和下段。高位攻击只要碰到格挡中的角色就会被挡，下蹲也可能让高位攻击打空。格挡成功时只扣该招伤害的约五分之一并短暂停顿，站防会被近身投技抓到。靠近训练靶后按 T 可以练习站防和蹲防。

在角色包的 **Arcade Move Set** 中可调各招的段位、伤害、攻击框、时序和动作帧。蹲踢和投技素材见 [Theo 蹲踢与投技帧表](ArtSource/PhotoFighter-CrouchAndThrow.png)。

命中时双方短暂停帧，接触点出现火花，挨打的一方进入受击硬直并被推开。轻击硬直为 0.13 秒，较强的攻击为 0.17–0.26 秒，投技为 0.27 秒。格挡火花为蓝色，格挡硬直为 0.09 秒。硬直期间不能移动、跳跃或出招。

普通拳、蹲拳、上勾拳和跳拳的基础收招为配置时长的 68%，其他攻击为 80%。连续出拳的疲劳最多额外增加 0.08 秒收招，停拳约 0.5 秒后开始消退。疲劳条只在单人靶场的血条下方显示。

角色和训练靶有独立的身体碰撞范围。走动时会被对方挡住，跳跃高度足够时可以越过对方。抱腰锁等需要交叠的动作按自身轨迹播放。

训练画面左上显示玩家头像和血量，右上显示训练靶。本地双人模式右上显示玩家二，头像跟随选角。命中后血条按剩余生命值缩短，按 **R** 恢复满血。

实际伤害按招式配置的 **65%** 取最近整数，非零伤害至少为 1。格挡后再按实际伤害的约五分之一扣血，受击硬直和击退仍按该招的原始伤害判断。

本地双人和局域网对战均为**先赢两回合取胜**。空血的一方会倒地，本回合结算后两人回到起始位置并回满血，上一回合倒地的角色起身后才能开打。先赢两回合的一方获胜，按 **R** 可清空比分再战（联机由房主操作）。本地玩家二使用方向键移动、跳跃和下蹲，**7 / 8** 出拳，**9 / 0** 出踢，右 **Shift** 格挡。

## 制作人物包

### 从范本创建新角色

1. 在 Unity 的 Project 窗口找到 [NewFighterTemplate.asset](Assets/Training/Art/NewFighterTemplate.asset)，用 **Cmd+D / Ctrl+D** 复制，然后给副本改名。范本已填好各招的默认段位、时间、伤害和判定框。
2. 在副本的 Inspector 里填写 **Display Name**，再把第一张待机图拖入 **Idle Frames → Element 0**。**Portrait** 和 **Biography** 可按需填写，未填头像时选角页会使用首张待机图。在 **Arcade Move Set** 展开各招，填入 **Windup / Active / Recovery Frames**。建议先完成待机、走路及四个基础攻击，再补齐其他动作。
3. 在场景的 **Training Arena → Selectable Fighters** 中，用副本替换一个空位，或把它加到列表末尾。点 **Play** 进入选角，填好首张待机帧的角色即可选择。

选填 **Knockout Frames** 和 **Rise Frames** 可替换倒地和起身动作。帧按播放顺序排列，锚点对齐地面，素材统一朝右。留空时会用现有姿势做过渡。

### 素材导入和尺寸

《拳皇 ’97》街机版运行在 Neo Geo MVS 上。硬件把 **16 × 16 px** 的图块拼成精灵，图块使用的调色板有 **15 个可见颜色加 1 个透明槽位**。**320 × 224 px** 是 NTSC 显示区域。整个人物帧由多个图块构成，因此按姿势留出空间即可。[SNK Neo Geo 开发手册](https://www.neogeodev.org/NG.pdf) · [MAME 街机版记录](https://github.com/mamedev/mame/blob/master/src/mame/snk/neogeo.cpp)

1. 以 **16 px 网格**整理自制或有权使用的透明 PNG。示例包的每帧为 **96 × 80 px**（6 × 5 个图块），角色朝右。需要更多空间的动作可以扩展画布，所有帧使用同一个脚底基准。
2. 导入为 **Sprite (2D and UI)**。单帧 PNG 选 **Single**，精灵图集选 **Multiple** 后在 **Sprite Editor** 切分。脚底在帧底边中央时用 **Bottom Center**，在其他位置时用 **Custom Pivot**。
3. 按时间顺序填入各姿势帧和每招的 **Windup / Active / Recovery Frames**。可对照 [RooftopBoxer.asset](Assets/Training/Art/RooftopBoxer/RooftopBoxer.asset) 查看填好素材的例子。跳跃帧使用透明背景，地面影子可单独填入 **Air Shadow**。在包的 Inspector 点 **Match Arcade Sprite Scale**，工具会用首张待机帧里完全不透明的像素算站立高度，为全包统一 PPU，并应用 Point 采样、关闭 mipmap 和默认纹理压缩。共享同一个 PNG 的人物包会一起受到导入设置的影响。目标站立高度约 **2.37 个 Unity 单位**。示例角色为 **71 px ÷ 30 PPU**。[Unity PPU 文档](https://docs.unity3d.com/cn/6000.0/ScriptReference/TextureImporterSettings-spritePixelsPerUnit.html)
4. 在角色包的 **Arcade Move Set** 中可调整各招的时序、伤害、命中停顿和攻击框，在 **Training Target** 中可调整受击框。按 **H** 对齐新动作。场景中的 **Training Target → Artwork** 可替换靶子贴图。

## 局域网联机

服务器需要 Python **3.10+**。上传 `Server/lan_server.py` 和完整的 `Builds/Web`，在工程目录运行：

```sh
python3 Server/lan_server.py --bind 0.0.0.0 --port 8080
```

同一内网的两台电脑打开同一个 `http://服务器内网IP:8080/`。服务器防火墙需允许内网访问 TCP 8080。如果已有静态站点或反向代理，把同一站点的 `/api/lan/` 转发给此服务并保留路径，游戏页面会使用同源地址。在 Unity 编辑器中调试时，通过 HTTPS 反向代理访问同一服务，并在 **Training Arena → Lan Server Url** 填写使用受信任证书的 HTTPS 服务地址。浏览器版直接请求当前站点的房间接口。

1. 主菜单选 **局域网**。列表会自动刷新，也能手动刷新。可按房间名或房间号搜索。
2. 房主填写房间名并创建，另一位玩家在列表点 **加入**。大厅显示两人的加入和准备状态。
3. 房主点 **选择地图**，在地图页确认。玩家二点 **准备**，之后房主可点 **开始对战**。更换地图后玩家二需要重新准备。
4. 两位玩家各用自己的键盘，操作与靶场一致。两边使用同版本游戏的默认角色。房主模拟对局，服务器转发玩家二的输入和对战状态。房主按 **R** 重置对局。任一玩家按 **Esc** 打开菜单时对局继续，选择**返回房间**会结束本局，让两人回到同一个等待房间。

房间保存在服务器内存中。房主离开、掉线超时或服务器重启后，其他玩家可以回列表重新加入房间。

## Web 构建

安装与编辑器版本匹配的 **Web Build Support** 后，从 **File → Build Profiles** 切换至 **Web**，使用 **Build And Run** 启动浏览器，点击游戏画面接收键盘输入。

仅试玩单机时，也可从本工作区的 `Webbox` 目录使用静态服务器启动已生成的版本：

```sh
python3 -m http.server 8000 --bind 127.0.0.1 --directory Builds/Web
```

在浏览器打开 `http://localhost:8000`。


<details>
<summary>原创舞台背景生成记录</summary>

使用内置 ImageGen 生成背景，再缩放到 480 × 270 并以 Point 方式导入 Unity。

> Use case: stylized-concept
> Asset type: an original in-game background for a side-on 2D arcade fighting game. Produce a full-bleed WIDE 16:9 game environment plate in detailed late-1990s Japanese 16-bit/32-bit arcade pixel-art style. Scene: a rooftop night market above a coastal rail district just after sunset. Peeling dark teal industrial siding, rooftop machinery and mesh railings in the middle distance, low rich plum and cobalt skyline, a faint coral horizon, small warm amber windows and a few restrained cyan lights. Left periphery has a small closed market stall with a weathered awning, right periphery has a rooftop water tower and access hut. The mood is lived-in and urban, saturated palette accents offset by near-black blues.
>
> Composition: exactly side-on fighter camera with straight horizontal ground across the full width. Distant skyline in the upper third, market details near the left and right edges. Keep the central half behind the future fighters visually quiet and darker, from 35% to 75% image height, with an iron railing and no bright central sign. A substantial walkable flat rain-dark rooftop fighting platform fills the bottom 32%, with a straight horizontal back edge at 67% image height and muted warm reflected lights on concrete tiles. Keep the floor flush and walkable all the way across, allowing feet to be composited at 77.5% of image height. The screen itself will be placed over this intact image. Rich hand-placed 1–3-pixel clusters with selective dithering and crisp stair-stepped edges, visual palette of a polished 1990s arcade stage at native ~480 × 270. No JPEG-like softness or modern filters. No characters, spectators, silhouettes of people, weapons, readable text, logos, UI, health bars, borders, or existing game assets.

</details>
