# 特质图标提示词（21 张，64×64）

> 用途：给特质系统批量生图，产出 `GameResources/ui/Icons/actor_traits/icon*.png`。
> 每条提示词自包含，复制即用。风格锚点是 WorldBox 原版图标 + 8-bit 像素；**题材锚点是战国至秦汉的中国**，不是欧洲纹章。
> 视觉方向跟随 [界面设计规范](../reference/UI_DESIGN_SYSTEM.md)：战国秦汉、漆与青铜、暖金。

## 一、为什么上一版会画出西欧王冠

像素风对了，题材错了。上一版写的是 `crown`、`castle`、`feather`、`heart`、`sword`——这些词在模型的训练分布里属于欧洲纹章与奇幻素材，像素风不但不抵消这个倾向，还会把它推向 8-bit 骑士游戏。

改法是把**词换成中国器物名**，并且把 `Ancient Chinese (Warring States to Han dynasty)` 提到对象描述之前。西式词与中式替代：

| 西式词（会跑偏） | 中式替代 |
|---|---|
| crown 王冠 | 冕冠 mianguan（冕板 + 玉旒） |
| castle / keep 城堡 | 阙 / 城楼（庑殿顶、朱门、门钉） |
| feather 羽毛 | 凤鸟 fenghuang（整只，带卷尾） |
| heart 心脏 | 桃（奉养之桃） |
| sword 长剑 | 戈（青铜 dagger-axe） |
| wheat 麦束 | 粟（禾穗下垂） |
| beast mouth 兽口 | 饕餮纹 taotie 面 |
| knight / shield / heraldry | 一律不出现 |

## 二、原版风格到底长什么样

| 维度 | 规格 |
|---|---|
| 画布 | 32×32，透明底，PNG，通常 2KB 以内 |
| 描边 | 1px 深色描边（漆黑 #211D17），把主体从背景里抠出来 |
| 明暗 | 每色 1–2 阶平涂，硬边高光；没有渐变、发光、柔和阴影 |
| 配色 | 暖金 #E8C87A、米白 #F5EDD6、朱红 #B83D2E、青铜绿 #5E7A66、漆黑 #211D17；一图 ≤8 色 |
| 造型 | 剪影优先，缩到 24px 还能认出是什么 |
| 构图 | 单个物体居中占 70–80%，四角留空，无边框无文字 |

色值取自 [UiPalette](../../Code/UI/Kit/UiPalette.cs)（GoldHex、Text、Seal、Lacquer），图标与窗口同族，不会像外挂素材。

## 三、通用负面词

模型有单独负面词输入框时贴上；没有就忽略，正向里已经写了 no text / no frame / no crown / no castle。

```
european, medieval, gothic, castle, keep, crown, tiara, scepter, throne, shield, heraldry, fleur-de-lis, knight, armor, cross, text, letters, watermark, logo, border, frame, drop shadow, gradient, glow, bokeh, 3d render, photorealistic, fine texture, multiple objects, busy background, blurry edges, soft focus, neon colors, anime, chibi face
```

## 四、生成与后处理

1. 生成尺寸用 1024×1024（或模型的最小方图），不要直接要 32×32。
2. 缩到目标尺寸：64×64（默认）或 32×32（与原版一致）。平滑插画用**面积平均**，源图本身已是像素画才用最近邻；双线性会把描边糊成灰边。
3. 量化到 8 色；超出的颜色往上面的五个色值收敛。
4. 检查描边闭合，断开处补 1px #211D17。
5. 清掉半透明像素（alpha 只留 0 / 255）。
6. 存 32×32 PNG，理想 <2KB。

裁切、留边、量化、存盘用现成脚本（抠完透明底直接丢进去）：

```powershell
python Tools/scripts/pack-trait-icons.py                 # docs/art/raw/*.png -> GameResources/ui/Icons/actor_traits
python Tools/scripts/pack-trait-icons.py --size 32       # 要原版尺寸
python Tools/scripts/pack-trait-icons.py --filter nearest  # 源图已是像素画
```

模型支持参考图时，先把认可的样张传进去当锚——同一批里风格漂移主要靠这个压。冕冠、阙这类器物模型见得少，**给一张实物或线描参考图比改十遍词都管用**。

## 五、十九条提示词

身份用器物、禀性用身体与天象、德行用动作与物件、门第用建筑逐级升格、生育用瓜藤。同组共享视觉语言，跨组不串味。

### 1. 国君 · `cn_sovereign`

文件：`iconSovereign.png`

```
WorldBox game art style, 8-bit pixel art game icon: a Chinese imperial ceremonial cap (mianguan): a flat black board tilted slightly forward, five short strings of small pale jade beads hanging from its front edge, black lacquered cap body, red silk cords tied under the board. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 2. 储君 · `cn_heir`

文件：`iconHeir.png`

```
WorldBox game art style, 8-bit pixel art game icon: a Chinese jade tablet (gui) with a pointed top, pale green jade with a red silk cord tied around its waist. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 3. 宗子 · `cn_clan_head`

文件：`iconClanHead.png`

```
WorldBox game art style, 8-bit pixel art game icon: a Chinese ancestral spirit tablet (muzhu): a narrow wooden tablet with a rounded top standing upright on a small black lacquered base, two shallow carved bands across its face. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 4. 太守 · `cn_governor`

文件：`iconGovernor.png`

```
WorldBox game art style, 8-bit pixel art game icon: a Chinese official seal (guan yin): a heavy square bronze block with gently sloping sides and a flat top, a narrow square stem rising from the top center with a small round hole drilled sideways through it, two short red cord ends hanging from the hole, dull green-brown patina. A solid block, not a bag, no handle, no strap Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 5. 天纵之才 · `cn_prodigy`

文件：`iconProdigy.png`

```
WorldBox game art style, 8-bit pixel art game icon: the profile of a young man's head in black silhouette, hair tied in a topknot (ji), a small four-pointed golden star floating above the knot. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 6. 圣质 · `cn_saint`

文件：`iconSaint.png`

```
WorldBox game art style, 8-bit pixel art game icon: a pale green jade disc (bi) carved with a fine grain pattern, one soft highlight on its upper left. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 7. 龙凤之姿 · `cn_phoenix`

文件：`iconPhoenix.png`

```
WorldBox game art style, 8-bit pixel art game icon: a small Chinese phoenix (fenghuang) in profile, orange-red body, long curling tail feathers, small white crest. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 8. 天日之表 · `cn_sunface`

文件：`iconSunFace.png`

```
WorldBox game art style, 8-bit pixel art game icon: a golden sun disc with eight short triangular rays, a black three-legged crow (jinwu) standing inside the disc. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 9. 刚戾 · `cn_fierce`

文件：`iconFierce.png`

```
WorldBox game art style, 8-bit pixel art game icon: a small bronze taotie mask: two bulging staring eyes, a wide snarling mouth with two long white fangs, symmetrical horn stubs on top. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 10. 沉猜 · `cn_suspicious`

文件：`iconSuspicious.png`

```
WorldBox game art style, 8-bit pixel art game icon: a single narrow eye with a heavy dark lid, set into a fragment of bronze with a curling cloud-scroll brow above it. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 11. 孝悌 · `cn_filial`

文件：`iconFilial.png`

```
WorldBox game art style, 8-bit pixel art game icon: two cupped hands offering up a small pink peach with one green leaf. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 12. 勤俭 · `cn_thrifty`

文件：`iconThrifty.png`

```
WorldBox game art style, 8-bit pixel art game icon: a bundle of foxtail millet stalks tied with twine, heavy drooping seed heads bending to one side. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 13. 悖逆 · `cn_rebel`

文件：`iconRebel.png`

```
WorldBox game art style, 8-bit pixel art game icon: a bronze dagger-axe (ge) with its wooden shaft snapped in two, the blade half tilted away from the handle half. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 14. 雄才大略 · `cn_strategist`

文件：`iconStrategist.png`

```
WorldBox game art style, 8-bit pixel art game icon: a bronze tiger tally (hufu) shown in profile, engraved gold inlay lines running down its body, a split seam down the middle. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 15. 门第·微 · `cn_tier_humble`

文件：`iconTierHumble.png`

```
WorldBox game art style, 8-bit pixel art game icon: a humble thatched hut with mud walls, one wooden door and a low fence of woven branches. Same camera, same lighting, part of a set of four Chinese courtyard-gate variants that escalate in grandeur. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 16. 门第·望 · `cn_tier_noted`

文件：`iconTierNoted.png`

```
WorldBox game art style, 8-bit pixel art game icon: a walled Chinese courtyard house, grey tiled gate roof, two stone steps and a wooden double door. Same camera, same lighting, part of a set of four Chinese courtyard-gate variants that escalate in grandeur. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 17. 门第·卿 · `cn_tier_minister`

文件：`iconTierMinister.png`

```
WorldBox game art style, 8-bit pixel art game icon: a red-lacquered Chinese gate house with rows of brass door studs and two round paper lanterns hanging at either side. Same camera, same lighting, part of a set of four Chinese courtyard-gate variants that escalate in grandeur. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 18. 门第·天潢贵胄 · `cn_tier_royal`

文件：`iconTierRoyal.png`

```
WorldBox game art style, 8-bit pixel art game icon: a Chinese palace gate tower with a double-eaved grey tiled roof, red columns and two flanking watchtowers (que). Same camera, same lighting, part of a set of four Chinese courtyard-gate variants that escalate in grandeur. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 19. 瓜瓞绵绵 · `cn_fruitful`

文件：`iconFruitful.png`

```
WorldBox game art style, 8-bit pixel art game icon: a ripe striped melon hanging from a curling vine with two leaves and a thin tendril. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 20. 命妇 · `cn_consort`

文件：`iconConsort.png`

```
WorldBox game art style, 8-bit pixel art game icon: a pair of Chinese flower-shaped gold hairpins (huachai) laid one across the other, each pin head a five-petaled gold blossom with a red silk tassel and three short hanging jade beads. Same camera, same lighting, part of a set of two Chinese hair-ornament variants that escalate in rank. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

### 21. 国夫人 · `cn_consort_queen`

文件：`iconConsortQueen.png`

```
WorldBox game art style, 8-bit pixel art game icon: a Chinese gold buyao hair ornament: a small phoenix with spread wings forms the head of the pin, a short fringe of chains hangs below it, each chain ending in a gold leaf and a tiny pale jade bead. Same camera, same lighting, part of a set of two Chinese hair-ornament variants that escalate in rank. Ancient Chinese (Warring States to Han dynasty) object and material culture: lacquer, bronze and jade. Single centered object filling about 80% of the frame, 32x32 pixel grid with chunky pixels, 1px dark lacquer outline (#211D17), flat two-tone cel shading, limited palette of warm gold (#E8C87A), cream (#F5EDD6), seal red (#B83D2E), bronze green (#5E7A66) and lacquer black, transparent background, hard edges, no anti-aliasing, no gradient, no glow, no shadow, no text, no frame, no background scenery. Ancient Chinese design only, no European medieval elements, no crown, no castle.
```

## 六、验收清单

- [ ] 32×32，透明底，alpha 只有 0 / 255
- [ ] 缩到 24px 仍能认出主体
- [ ] 描边闭合，无灰边、无半透明过渡
- [ ] 颜色 ≤8，落在上面五个色值附近
- [ ] 无文字、无边框、无底板
- [ ] **无任何欧洲元素**：没有王冠尖、没有盾形、没有尖拱、没有十字
- [ ] 文件名与 `TraitIds` 常量一一对应

## 七、容易出错的几张

- **国君**：模型最容易画成三尖王冠。若仍跑偏，把整句换成 `a black lacquered board balanced on a black cap, with strings of tiny jade beads hanging from the front`，先求「不是王冠」，再求细节。
- **太守**：这一张最容易翻车。第一版写 `arched loop knob` 出的是**手提包**——拱形环被读成提手，方体被读成包身。中文官印的钮是**方柱或覆斗**，不是圆环；所以提示词里必须有 `square stem`，并且明写 `not a bag, no handle`。
  万一还是像包，换成印面这一版：

```
WorldBox game art style, 8-bit pixel art game icon: a Chinese official seal seen from the side, tilted so its carved face shows: a square bronze block with a stepped top, the lower face covered in a square patch of red seal paste with abstract raised strokes in it, dull green-brown bronze, no readable characters
```

  红印面这一版辨识度最高（中国印章＝红方块＋浮雕笔画），代价是笔画在 32px 会糊成纹路，正好可以当纹理看。
- **门第四张**：一定要连出，`que`（阙）和门钉是中式识别点；单独生成「府邸」会跑成欧式庄园。
- **天日之表**：如果三足乌画不出来，退成「日轮 + 云纹」也比欧洲太阳纹章强。
- **孝悌**：不要写 `heart`，写了就出解剖心脏或圣心图案。
- **命妇 / 国夫人**：这两张的翻车点是「首饰」被读成**西式发夹、蝴蝶结或新娘头饰**。命妇必须写 `pair of` {`hairpins`} 与花形簪头，国夫人必须写 `phoenix` 作簪首 + 下垂链条；两张都不写 `tiara`、`diadem`、`crown`。国夫人若出「整个头冠」，改成 `a single hairpin lying diagonally, chains hanging from its lower end`，先保证是单支首饰不是冠。

## 八、成品状态（2026-11-15 定稿，不返工）

- 19 张 2048×2048 原图在 `docs/art/raw/1.png`…`19.png`（编号＝本文第五节序号），经 `Tools/scripts/pack-trait-icons.py` 统一成 64×64、8 色、alpha 只留 0/255，落在 `GameResources/ui/Icons/actor_traits/icon*.png`（1064–3193 字节，合计 42.9 KB）。
- 第 20、21 条（命妇 / 国夫人）2026-11-20 出图。这两张原图是 2048 的高密度像素画、边上带抗锯齿灰边，旧管道（BOX 直缩 + 逐图 median-cut）会缩成十几色灰阶、链条发糊；故 `pack-trait-icons.py` 为这两张单开 `EXACT_PALETTE` 路径：「预乘 alpha 缩到 128 → NEAREST 降到 64 → 映射固定八色板」，与其余 19 张的观感对齐。其余图仍走旧路径，重跑逐字节不变。
- 出图 64×64，游戏内按 32 显示，留 2 倍余量给高分屏与 UI 缩放。
- 2 倍预览：`docs/art/trait-icons-64-review.png`。
- 已知不完美、已决定接受（不重出）：① 国君冕冠冕板偏大、冠身偏弱，远看略像垂旒的案几；② 宗子木主偏金色高碑，与储君玉圭同为「竖长牌」形；③ 悖逆断戈断口不明显，读作完整戈。三者只在 64px 逐张比对时才看得出，32px 显示不外露。

