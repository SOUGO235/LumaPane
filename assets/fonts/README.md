# Google Sans 本地字体子集

[English](#english) · [复现脚本](#python) · [SHA-256](#sha-256)

LumaPane 使用 Google Sans 显示拉丁文字。中文由系统字体回退显示，无需将随附字体安装到 Windows。此目录中的字体经过精简，版权归原作者所有。Google 和 Google Sans 是 Google LLC 的商标。LumaPane 是独立项目，与 Google LLC 无隶属或赞助关系。

| 文件 | 用途 | 字重 | 字节数 |
| --- | --- | --- | ---: |
| `GoogleSans-Regular.ttf` | WPF 正文 | 400 | 114712 |
| `GoogleSans-SemiBold.ttf` | WPF 标题及强调 | 600 | 114900 |
| `GoogleSans-Latin.woff2` | 嵌入式网页 | 可变 400–700 | 61384 |

两份静态字体共用 `Google Sans` 家族名。生成时固定 `opsz=18`、`GRAD=0`，保留原字体中的常用拉丁字符、扩展字母、变音符、数字、标点、货币和部分数学符号。三个文件各包含 648 个 Unicode 码位和 1123 个字形。下方代码列出了精确范围。

## 来源

- [Google Fonts 中的 Google Sans](https://github.com/google/fonts/tree/main/ofl/googlesans) 提供[原始可变字体](https://raw.githubusercontent.com/google/fonts/main/ofl/googlesans/GoogleSans%5BGRAD,opsz,wght%5D.ttf)及[版本元数据](https://github.com/google/fonts/blob/main/ofl/googlesans/METADATA.pb)。
- 元数据指向 [Google Sans v14.000](https://github.com/googlefonts/googlesans/releases/tag/v14.000) 和[对应源码](https://github.com/googlefonts/googlesans/tree/5c8f512c5fb42a7be099b951a7c097f96209c78e)。
- 版权 © 2025 The Google Sans Project Authors。字体适用 [SIL Open Font License 1.1](OFL.txt)，另见[上游商标说明](TRADEMARKS.md)。两份文本均完整保留。发布字体时请随附这两份文件。

## 复现

在独立目录保存上面的原始可变字体并命名为 `GoogleSans-VF.ttf`，同目录放入上游 [OFL.txt](https://raw.githubusercontent.com/google/fonts/main/ofl/googlesans/OFL.txt) 和 [TRADEMARKS.md](https://raw.githubusercontent.com/google/fonts/main/ofl/googlesans/TRADEMARKS.md)。使用 Python 3.13，在虚拟环境安装 `python -m pip install fonttools==4.69.1 Brotli==1.2.1`。在此目录运行[复现脚本](#python)，结果写入 `subset/`。如上游主分支已更新，请以 v14.000 与代码中的输入 SHA-256 为准。

## English

[中文](#google-sans-本地字体子集) · [Build script](#python) · [SHA-256](#sha-256)

LumaPane embeds subsets of Google Sans for Latin text. Windows supplies fallback fonts for Chinese. You can use LumaPane without installing the bundled fonts on your system.

| File | Used for | Weight | Bytes |
| --- | --- | --- | ---: |
| `GoogleSans-Regular.ttf` | WPF body text | 400 | 114712 |
| `GoogleSans-SemiBold.ttf` | WPF headings and emphasis | 600 | 114900 |
| `GoogleSans-Latin.woff2` | Embedded web views | Variable 400–700 | 61384 |

Both static fonts use the family name `Google Sans`. The build fixes the optical size at `opsz=18` and grade at `GRAD=0`. Each file contains 648 Unicode code points and 1,123 glyphs, including Latin letters, extended characters, diacritics, digits, punctuation, currency symbols and selected mathematical symbols. The shared script lists the exact character ranges.

### Sources and license

- The [Google Fonts directory](https://github.com/google/fonts/tree/main/ofl/googlesans) provides the [original variable font](https://raw.githubusercontent.com/google/fonts/main/ofl/googlesans/GoogleSans%5BGRAD,opsz,wght%5D.ttf) and [version metadata](https://github.com/google/fonts/blob/main/ofl/googlesans/METADATA.pb).
- The metadata points to [Google Sans v14.000](https://github.com/googlefonts/googlesans/releases/tag/v14.000) and its [source revision](https://github.com/googlefonts/googlesans/tree/5c8f512c5fb42a7be099b951a7c097f96209c78e).
- Copyright © 2025 The Google Sans Project Authors. The fonts are licensed under the [SIL Open Font License 1.1](OFL.txt). Include the license and [trademark notice](TRADEMARKS.md) when distributing these fonts. Both documents are included here in full.

Google and Google Sans are trademarks of Google LLC. LumaPane is an independent project with no affiliation with or sponsorship from Google LLC.

### Rebuild the subsets

1. In a separate directory, save the original variable font as `GoogleSans-VF.ttf` alongside the upstream [OFL.txt](https://raw.githubusercontent.com/google/fonts/main/ofl/googlesans/OFL.txt) and [TRADEMARKS.md](https://raw.githubusercontent.com/google/fonts/main/ofl/googlesans/TRADEMARKS.md). If the upstream main branch has changed, use v14.000 and check the input SHA-256 in the script.
2. In a Python 3.13 virtual environment, run `python -m pip install fonttools==4.69.1 Brotli==1.2.1`.
3. Run the [script](#python) in that directory. Compare the three font files in `subset/` with the [expected checksums](#sha-256).

## Python

```python
from pathlib import Path
from hashlib import sha256
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont

output = Path("subset")
output.mkdir(exist_ok=True)
source = Path("GoogleSans-VF.ttf")
assert sha256(source.read_bytes()).hexdigest() == (
    "d0a87d835a944b8b40d0e82a5651bb59ab97b936a2aeed5946eb57e7b2a3a90a")
ranges = [(0x20, 0x7e), (0xa0, 0x36f), (0x1e00, 0x1eff), (0x2000, 0x22ff),
          (0x25a0, 0x25ff), (0x2713, 0x2713), (0x2715, 0x2715),
          (0x275b, 0x275e), (0xfeff, 0xfeff), (0xfffd, 0xfffd)]
keep = {cp for a, b in ranges for cp in range(a, b+1)}
font = TTFont(source, recalcTimestamp=False)
expected = set(font.getBestCmap()) & keep
options = subset.Options()
options.name_IDs = list(range(18))
options.layout_features = ["*"]
options.layout_scripts = ["DFLT", "latn"]
options.notdef_outline = True
options.recalc_average_width = True
options.recalc_max_context = True
sub = subset.Subsetter(options=options)
sub.populate(unicodes=expected)
sub.subset(font)
base = instantiateVariableFont(font, {"opsz": 18, "GRAD": 0}, inplace=True)
for weight, style in [(400, "Regular"), (600, "SemiBold")]:
    static = instantiateVariableFont(base, {"wght": weight}, inplace=False)
    if "STAT" in static:
        del static["STAT"]
    name = "GoogleSans-" + style
    fields = {1: "Google Sans", 2: style, 3: "14.000;GOOG;" + name + "-Latin",
              4: "Google Sans " + style, 6: name, 16: "Google Sans", 17: style}
    for key, value in fields.items():
        static["name"].setName(value, key, 3, 1, 0x409)
    os2 = static["OS/2"]
    os2.usWeightClass = weight
    os2.fsSelection = (os2.fsSelection & ~0x61) | (0x40 if weight == 400 else 0)
    static["head"].macStyle &= ~3
    static.recalcTimestamp = False
    static.save(output / (name + ".ttf"))
base.flavor = "woff2"
base.recalcTimestamp = False
base.save(output / "GoogleSans-Latin.woff2")
for filename in ["OFL.txt", "TRADEMARKS.md"]:
    (output / filename).write_bytes(Path(filename).read_bytes())
```

## SHA-256

生成文件校验值 · Expected checksums for the generated files

```text
5fea63ed20e9f0af5f9adc65362646a9c17db7b2f3a0510d7c21eb6e8b3f48d5  GoogleSans-Regular.ttf
6a6a9fc703628a8d61e6677db57d5702a603588bef7ffb8d099028dc388477c2  GoogleSans-SemiBold.ttf
3017a71ff32823cd3418b23c74dd32c3c29f57c3d81ed566c2e3894c89576782  GoogleSans-Latin.woff2
```
