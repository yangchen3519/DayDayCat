# 桌面小猫素材

这些 PNG 由内置 imagegen 工具生成，以项目原有的 `Kitten.png` 为造型和光线参考。它们是二维动图的离线制作素材。应用只加载 `Films` 中的透明 GIF，旧的玩具图集不参与播放。下文记录原始图集的提示词和替换规则。

二维对照版的动作参考包括 Tatyana Rubleva 拍摄的[追羽毛](https://unsplash.com/photos/the-cat-is-playing-with-a-toy-EbInppVCh8k)和 Hanna 拍摄的[猫爪与球](https://www.pexels.com/photo/a-tabby-cat-playing-with-a-ball-8322212/)。仅参考动作和遮挡关系，未将这两张照片嵌入程序。当前默认播放的视频版使用原猫图片作为视频生成参考，详见项目根目录的 README。

## 品种和图集顺序

1. `Calico.png` — the very same calico kitten in the reference, preserving its exact orange left and black right face patches, white chest and legs, and golden eyes
2. `Ragdoll.png` — a fluffy grey-and-white bicolor Ragdoll kitten with silver grey ears, grey mask framing an inverted white V blaze, white chest and paws, fluffy tail and vivid blue eyes
3. `Siamese.png` — a seal point Siamese kitten, smooth short creamy beige coat with dark chocolate face mask, dark ears, feet and tail, bright blue eyes
4. `Tabby.png` — a short-haired golden brown mackerel tabby kitten with distinct dark tiger stripes on forehead, cheeks, legs, tail and back, light chin and amber-green eyes
5. `Blue.png` — a British Shorthair kitten with plush solid blue-grey fur, round face and big copper eyes
6. `Ginger.png` — an orange-and-white bicolor kitten, ginger ears and tabby patches, white blaze, round white muzzle, white bib, white mittens and golden eyes
7. `Tuxedo.png` — a black-and-white tuxedo kitten with a black cap and ears, white nose blaze, white muzzle, white bib and white socks, bright green eyes
8. `Black.png` — a pure black short-haired Bombay kitten with lustrous jet black fur, round bright golden eyes and black paws, preserve fine highlights on the dark fur
9. `Bangs.png` — a funny little white shorthair kitten with an unmistakable black side-parted fringe of fur across its forehead and ears, a small distinct rectangular patch of pure black fur centered on the upper lip directly BELOW its pink nose like a tiny square moustache, round amber eyes, white cheeks, white body and white legs, black tail. The black tiny moustache and side-parted bangs must be present on all six poses. Natural cat markings only

## 基础动作

每个品种各生成一次，以对应英文描述替换 `BREED`。输入参考图为 `Kitten.png`。

```text
Use case: precise-object-edit
Asset: desktop pet animation sprite atlas. Image 1 is the pose and photography reference. Create ONE wide 3:2 landscape transparent PNG containing precisely SIX fully isolated full-body photographs of the SAME kitten, equally spaced in an invisible 3 column x 2 row grid of square cells. Match the reference's adorable young age, size, curious slightly tilted head, studio light, photoreal fur, proportions and tail wrapped toward the viewer's RIGHT. Replace the breed throughout with BREED.
Frame order exactly:
Top LEFT: sitting facing camera, eyes wide open, both front paws down.
Top CENTER: identical sitting pose and position, both eyes gently closed, blink.
Top RIGHT: sitting, eyes looking up to viewer's left, ONE front paw held HIGH on viewer's LEFT, toe beans visible as in reference.
Bottom LEFT: crouched down eating kibble from a small pale duck-egg blue bowl just like the reference.
Bottom CENTER: sitting, head tracking to viewer's left, same front paw halfway raised extending sideways to viewer's LEFT, playfully swatting at the air (no toy).
Bottom RIGHT: sitting, looking down at the same small pale duck-egg blue empty ceramic food bowl in front, one raised front paw touching its rim to tap it, mouth well above bowl, NOT eating.
Ensure accurate feline anatomy. Soft detailed studio photography. Six evenly sized kittens fully inside their separate cells with 10% clear padding all around, no cropped fur, toes, tails or ears. Preserve 100% true transparent alpha between and behind subjects. No floor, text, graphics, labels, outlines, grid lines or shadows.
```

## 共享动作

每组各生成一次。组 1 的输入依次为 Calico、Ragdoll、Siamese、Tabby，组 2 的输入依次为 Blue、Ginger、Tuxedo、Black。以对应的品种描述替换 `BREED1` 至 `BREED4`。

### Actions1.png 和 Actions2.png

```text
Use case: precise-object-edit
Asset: companion cat animation sprites for desktop. Produce a single SQUARE transparent PNG sprite atlas of 16 studio photographs. EXACTLY 4 columns by 4 rows in a regular invisible grid, one kitten per square. Reference photos 1,2,3,4 show respectively the four individual kittens for ROW 1, ROW 2, ROW 3, ROW 4. Preserve those exact faces, colors, markings, age, anatomy and studio lighting. Change the poses.
ROW 1 only BREED1.
ROW 2 only BREED2.
ROW 3 only BREED3.
ROW 4 only BREED4.
In EACH row show that same kitten in these FOUR different actions, left to right:
COLUMN 1, playfully pouncing toward the upper left, hind legs planted, both front paws stretched UP in the air reaching for an invisible toy, wide open eyes looking up left.
COLUMN 2, doing a deep play bow stretch toward viewer's left, chest on the ground, front legs stretched forward, back arched and rump high, tail up.
COLUMN 3, sitting up eyes closed grooming, licking a paw held against its cheek with its little pink tongue.
COLUMN 4, peacefully fast asleep curled up in a ball with head nestled on paws.
16 separate isolated kittens centered within their individual square cells, consistent photo scale. Leave clear transparent margins between every kitten so each can be cropped separately. No cropping, no overlap. Real detailed fur, clean high resolution photographic cutout on true transparent alpha. No graphic elements, floor, dividers, shadows, collars, toys, bowls, labels or text.
```

### Knock1.png 和 Knock2.png

```text
Use case: photorealistic-natural
Asset: a wide landscape transparent photographic animation sprite sheet, 4 columns x 2 rows, 8 separate full-body kittens on genuine transparent alpha. Images 1,2,3,4 are four individual breed references. In each reference carefully match its BOTTOM RIGHT kitten, its coat, pose, scale and empty ceramic bowl. Each breed has a pair of poses before/after tapping. Every kitten sits facing forward, head bent very slightly looking down toward a small EMPTY pale duck-egg-blue ceramic food bowl on the ground, just in front of its paws on viewer's left. No kitten is drinking or eating. The same small round blue bowl in every cell, centered at 38% from left, 85% down in each square cell.
In columns ONE and THREE the near front paw (viewer's left) is RAISED several inches in the air directly ABOVE the bowl, bent at chest height, leaving a clearly visible transparent gap between paw and rim, about to knock on its edge. In columns TWO and FOUR the same cat extends its paw down onto the bowl, pressing the rim with its toes. Pose pair must match exactly except for the paw.
Top row, cells 1 and 2: BREED1, raised paw then lowered paw. Top row, cells 3 and 4: BREED2, raised paw then lowered paw.
Bottom row, cells 1 and 2: BREED3, raised paw then lowered paw. Bottom row, cells 3 and 4: BREED4, raised paw then lowered paw.
Strictly two rows of FOUR kittens. Exact same framing, scale and bowl placement in every cell, studio detail, photorealistic cutouts, full ears and feet and bowl in frame, transparent gaps between all cells, no overlap or cropping. No text, graphics, dividers, collar, toys, food, ground or shadow.
```

### Pounce1.png 和 Pounce2.png

```text
Use case: precise-object-edit
Desktop pet sprite sheet for pouncing on a rolling ball. A square TRANSPARENT atlas in an exact invisible 2 COLUMN by 4 ROW grid of EIGHT isolated, photorealistic full-body photographs. Each cell is a wide horizontal rectangle, twice as wide as tall. 4 kitten breeds in 4 rows. Match each kitten from the provided reference images, its coat markings and eye color, lighting and proportions exactly. Image 1 is the breed for row 1 only, Image 2 for row 2, Image 3 for row 3, Image 4 for row 4.
ROW 1: BREED1.
ROW 2: BREED2.
ROW 3: BREED3.
ROW 4: BREED4.
In left column each kitten is facing LEFT in 3/4 profile, body low and all paws tucked, back ready to spring, eyes wide focused on an imaginary spot on ground to the LEFT. In right column, same kitten springing LEFT with front paws extended forward at ground level, reaching to grab an invisible toy on the floor, hindquarters pushing off, playful long horizontal silhouette lunging down to the left. Front toes are at lower left corner of cell. ALL kittens look to lower left. NO actual ball or toy, no objects. Preserve complete tails, ears and paws within each cell, leave transparent margins between every kitten. No graphic elements or shadows, no text, no lines. Clean alpha cutout.
```

## 八嘎猫的 Actions3.png

输入参考图为 `Bangs.png`。

```text
Use case: precise-object-edit
Desktop pet animation sprites, a wide horizontal transparent PNG in an exact invisible 4 COLUMN x 2 ROW grid of EIGHT equal square cells. Eight full body photorealistic cutouts of the exact same kitten as image 1. Preserve its funny tiny black moustache and black side-parted hair fringe throughout, white body, black tail and amber eyes, same lighting and soft detailed fur. Top row left to right: 1, playfully pouncing up raising both front paws toward upper left, hind feet on ground. 2, doing a deep play bow stretch toward viewer's left, chest on the ground, front legs stretched forward, back arched and rump high, tail up. 3, sitting grooming, licking a paw against its cheek. 4, peacefully sleeping curled up in a ball head tucked on paws. Bottom row left to right: 1, sitting in front of small empty pale duck-egg blue ceramic bowl from reference, one paw held in air above the rim ready to tap it, with a visible gap. 2, identical but paw lowered touching rim of bowl, as in reference bottom right. 3, crouching at ground level toward LEFT, paws tucked ready to spring, intently looking down left. 4, springing to the LEFT horizontally, both front paws outstretched to grab invisible ball at floor level, nose and front paws at lower left. No ball or toys or objects other than the two bowls. All kittens fully contained with padding, transparent margins between every kitten, no cropping. No shadows, graphics, text or dividers. Clean transparent alpha cutout.
```

## 玩具 Toys.png

```text
Use case: photorealistic-natural
Asset: transparent photographic sprite sheet of two real cat toy props for a photographic desktop kitten. Wide LANDSCAPE canvas 2:1, transparent background. Two separate objects evenly spaced in two identical invisible square cells. Each one a very sharp, detailed, complete isolated catalog product photo. No text, no cat, no hands, no floor.
On the LEFT half, centered at x=25%, y=50%: a single extremely realistic spherical miniature fuzzy hand-wound yarn ball for a kitten in vibrant warm burnt coral orange wool, with a few cream natural wool strands wrapped through the red yarn at an angle like a real ball of yarn. Clearly defined large diagonal intersecting windings, a few fine fluffy fibers along the silhouette, tactile handmade texture, dense, round orb, no loose tail or string. Soft diffuse studio illumination, clear round volume and depth, darker at the bottom. The ball's diameter is 80% of the image height.
On the RIGHT half, centered at x=75%: an actual cat teaser wand refill, a bunch of three large fluffy, wispy, natural dyed feathers hanging vertically DOWN from a tiny round shiny brass jingle bell with a small loop at the TOP. One long soft turquoise feather curving to the left, a fluffy shorter coral red feather to the right, and an ivory feather in between, detailed fine barbs and shafts. Feathers gently splayed, short soft downy plumes near the golden bell. No cord above the bell and no handle. Fully visible including loop and plume tips. 86% height.
Both objects isolated from edge and each other with generous clear margins, true transparent alpha. No ground shadow, no graphics, no lettering, no outlines.
```
