# 桌面小猫原图

三花使用本目录的 [Calico.png](Calico.png)。其余八个品种使用本目录图集左上角的坐姿。图集由内置 imagegen 工具生成，造型和光线参考三花原图。

[打包工具](../../tools/PackMotion.cs) 取三花原图左上角的 627 × 627 像素，其余图集取 512 × 512 像素，生成每个品种的待机图。程序使用 [motion](../motion/) 中的待机图和动作序列。

## 品种和图集

- `Ragdoll.png` — a fluffy grey-and-white bicolor Ragdoll kitten with silver grey ears, grey mask framing an inverted white V blaze, white chest and paws, fluffy tail and vivid blue eyes
- `Siamese.png` — a seal point Siamese kitten, smooth short creamy beige coat with dark chocolate face mask, dark ears, feet and tail, bright blue eyes
- `Tabby.png` — a short-haired golden brown mackerel tabby kitten with distinct dark tiger stripes on forehead, cheeks, legs, tail and back, light chin and amber-green eyes
- `Blue.png` — a British Shorthair kitten with plush solid blue-grey fur, round face and big copper eyes
- `Ginger.png` — an orange-and-white bicolor kitten, ginger ears and tabby patches, white blaze, round white muzzle, white bib, white mittens and golden eyes
- `Tuxedo.png` — a black-and-white tuxedo kitten with a black cap and ears, white nose blaze, white muzzle, white bib and white socks, bright green eyes
- `Black.png` — a pure black short-haired Bombay kitten with lustrous jet black fur, round bright golden eyes and black paws, preserve fine highlights on the dark fur
- `Bangs.png` — a funny little white shorthair kitten with an unmistakable black side-parted fringe of fur across its forehead and ears, a small distinct rectangular patch of pure black fur centered on the upper lip directly BELOW its pink nose like a tiny square moustache, round amber eyes, white cheeks, white body and white legs, black tail. The black tiny moustache and side-parted bangs must be present on all six poses. Natural cat markings only

## 原始图集的生成提示词

每个品种各生成一次，以对应英文描述替换 `BREED`。输入参考图为 `Calico.png`。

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
