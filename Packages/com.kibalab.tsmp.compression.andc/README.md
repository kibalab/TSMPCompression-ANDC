# TSMP Compression ANDC

[English](https://github.com/kibalab/TSMPCompression-ANDC#readme) · [한국어](https://github.com/kibalab/TSMPCompression-ANDC/blob/main/README.ko.md) · [日本語](https://github.com/kibalab/TSMPCompression-ANDC/blob/main/README.ja.md)

| Package | Version |
| --- | --- |
| TSMP Core | 1.3.0 |
| TSMP Compression ANDC | 0.2.0 |
| ANDC | 0.3.0 (UPM), `>=0.3.0` (VPM) |

Install Core and a codec on both endpoints. In native Unity select **Compression > New** for a compatible component, or mark a field `[TransSync, Compressable]` and choose **ANDC**. Match profiles and network IDs. Update receivers first. Udon scripts need standard values; compressed playback requires a compatible GPU reader.

양쪽에 Core와 코덱을 설치하세요. 일반 Unity에서는 **Compression > New**로 프로필을 선택하거나 `[TransSync, Compressable]` 필드에 **ANDC**를 지정합니다. 네트워크 ID와 프로필을 맞추고 수신측부터 업데이트하세요. Udon에서 직접 읽는 값은 표준 형식으로 보내고 압축 데이터는 호환 GPU 리더로 읽으세요.

両端に Core とコーデックをインストールします。通常の Unity では **Compression > New** からプロファイルを選ぶか、`[TransSync, Compressable]` のフィールドに **ANDC** を指定します。ネットワーク ID と設定を合わせ、受信側から更新してください。Udon で直接読む値は標準形式で送信し、圧縮データには対応する GPU リーダーを使います。

For a fixed-length numeric field, set **Model** and **Layout → Bounded Compact** on both ends. Leave **Standard** for variable lengths. Update CPU and shader readers before enabling **Quantize Corrections** on the numeric model importer. [Field settings and packet budgets](https://kibalab.github.io/TSMP-Core/developer/compression/#numeric-models)

[Profiles](https://kibalab.github.io/TSMP-Core/guides/compression/?platform=unity) · [ANDC](https://kibalab.github.io/ANDC/) · [MIT](LICENSE.md)
