# TSMP Compression ANDC

[English](README.md) · [한국어](README.ko.md) · [日本語](README.ja.md)

TSMP がテクスチャを生成する前に、選択したフィールド、Transform 配列、ヒューマノイドのポーズを [ANDC](https://github.com/kibalab/ANDC) で圧縮します。エンコーダーや映像コーデックを替えずに、一つのフレームにより多くの値を収められます。圧縮しないフィールドも一緒に送れます。

[インストール](https://kibalab.github.io/TSMP-Core/ja/getting-started/installation/?platform=unity) · [圧縮設定](https://kibalab.github.io/TSMP-Core/ja/guides/compression/?platform=unity) · [ANDC マニュアル](https://kibalab.github.io/ANDC/ja/) · [リリース](https://github.com/kibalab/TSMPCompression-ANDC/releases) · [Issues](https://github.com/kibalab/TSMPCompression-ANDC/issues)

## インストール

Unity 2022.3 に [TSMP Core 1.3.0](https://github.com/kibalab/TSMP-Core/releases/tag/v1.3.0) と [Luma4](https://github.com/kibalab/TSMPCodec-Luma4) などのコーデックを導入します。アダプター自体は映像コーデックではありません。

- **[VPM](https://vpm.kiba.red/) または UPM レジストリ**：Core 1.3.0 とコーデックを導入します。Core はアダプター 0.2.0 を、アダプターは ANDC 0.3.0 を要求します。VPM では最小バージョン、UPM では指定バージョンです。以前のバージョンを直接指定している場合は更新または解除してください。
- **ローカル UPM**：プロジェクトの `Packages/manifest.json` に [4 パッケージのパス](https://kibalab.github.io/TSMP-Core/ja/getting-started/installation/?platform=unity#package-installation)をまとめて追加します。

**受信側から更新してください。** 古いデコーダーは圧縮フィールドが一つでもあるとフレーム全体を拒否する場合があります。新しいポーズ形式を送信する前に受信シェーダーも再ビルドしてください。

## 学習なしでフィールドを圧縮する

通常の Unity プロジェクトで、両側に `StageLightSync.cs` を追加します。アセンブリ参照は `K13A.TSMP.Core` だけで十分です。クラスに付けたプロバイダー ID で ANDC を選択します。

```csharp
using K13A.TSMP;
using K13A.TSMP.Udon;
using UnityEngine;

[TSMPCompression("com.kibalab.andc")]
public sealed class StageLightSync : TSMPNetworkBehaviour
{
    [TransSync("positions"), Compressable(MaxError = 0.0005f, Capacity = 32)]
    public Vector3[] positions = new Vector3[32];

    [TransSync("flags"), Compressable(Lossless = true, Capacity = 128)]
    public bool[] flags = new bool[128];

    [TransSync("cue")] public int cue;

    public bool sendDemo;
    public Transform preview;

    public override void TSMPBeforeEncode()
    {
        if (!sendDemo) return;
        for (int i = 0; i < positions.Length; i++)
        {
            float t = 0.01f * cue + i;
            positions[i] = new Vector3(Mathf.Sin(t), Mathf.Cos(t), i * 0.125f);
        }
        for (int i = 0; i < flags.Length; i++)
            flags[i] = i % 3 == 0;
        cue++;
    }

    public override void OnTSMPVariableReceived()
    {
        base.OnTSMPVariableReceived();
        if (!sendDemo && preview && positions != null && positions.Length > 0)
            preview.localPosition = positions[0];
    }
}
```

1. 標準の TSMP で送受信できる状態にします。両側の **Network ID** を合わせ、**Compression > Default (ANDC)** のまま両側で **Apply Setup** を実行します。
2. 送信側だけで **Send Demo** を有効にし、比較のため **Send Mode > Always** を選びます。受信側は **Discrete** にし、空の子オブジェクトを **Preview** に割り当てます。
3. Play Mode で子が半径 1 の円を描くこと、`cue` が増え、`flags` が三つごとにオンになることを確認します。位置の許容誤差は軸ごとに 0.0005 です。フラグは可逆圧縮、`cue` は標準形式です。
4. 入力と送信間隔を保ち、送信側だけ **Compression > None** にして **Payload Bytes** を比較します。`OnTSMPVariableReceived` は各フィールドを復元するたびに呼ばれます。

## プロファイルと標準形式への切り替え

相関のある数値配列では **ANDC Fields** アセットの **Model** に学習済みベクトルモデルを指定します。送受信で同じプロファイルを使い、学習時の並び順、範囲、誤差上限を合わせます。フィールドの容量を省略するとモデルから要素数を求めます。容量や回転型が一致しない場合は拒否します。Standard 形式では全長の配列だけにモデルを使い、短い配列には通常のパッキングを使えます。単一値と可逆フィールドにはモデルを使いません。設定を変更したらシェーダーレイアウトも再生成してください。

**Compression > New** でプロファイルを作ります。**Field Compression** では **Inherit** でコンポーネントの設定を継承し、**None** で個別に圧縮を解除できます。同じアセットを共有すると変更が全使用箇所に及びます。コードから変更したら `Invalidate()` を呼んでください。

| 対象 | プロファイル | 両側で合わせる設定 |
| --- | --- | --- |
| `[TransSync, Compressable]` | ANDC | 標準の 15 型、キー、容量、精度 |
| ブレンドシェイプ | ANDC Array Compression | インデックスとウェイト範囲。受信側でも選択項目に限定 |
| ローカル Transform 配列 | ANDC Array Compression | 対象順、親座標系、位置・回転・スケールの精度 |
| ヒューマノイド | ANDC Pose Compression | 同じ [AND2 モデル](https://kibalab.github.io/ANDC/ja/training/)、関節、階層、基準姿勢、ルート空間、角度上限。リターゲットなし |

配列とポーズは **Automatic Budget**、フィールドは **Byte Limit = 0** から始めます。上限には圧縮ヘッダーも含みます。**Fallback to Standard** を有効にしたときの動作は次のとおりです。

- 通常のフィールドと配列では、圧縮に失敗した場合やサイズが減らない場合に標準形式を試します。
- ポーズは圧縮に成功すると、標準形式より大きくてもそのまま送信します。上限超過などで失敗した場合だけ標準 v4 を試します。

切り替えが無効な場合や標準形式も上限を超える場合、その値は今回の送信から外れます。ほかのフィールドは送信できます。圧縮専用のシェーダーを使う場合は切り替えを無効にするか、両形式に対応させてください。

固定長配列は両側で **Layout → Bounded Compact** を選択できます。ANDC Compact/2 を使い、[128 チャンネルの試験](Validation~/Results.md#numeric-field-measurements)では毎回 12 B 削減できました。このモデルで範囲が 0～1、誤差が 0.002 なら、パックした 141 B とヘッダー 7 B に対してフィールド上限は 148 B です。元の配列はこの上限に収まりません。長さが変わる場合は既定の Standard を使ってください。受信側は異なるスキーマを拒否します。

**8 ビット補正（任意）。** 先に受信側の CPU コードとシェーダーを ANDC 0.3.0 で更新し、再ビルドします。送信側のフィールド設定ではなく数値 ANDV インポーターで **Quantize Corrections** を有効にします。既定はオフです。条件を満たす Bounded Compact 配列で[制御値 28](https://kibalab.github.io/ANDC/ja/packets/#numeric-corrections) を許可します。回転は対象外です。同じ試験で NetworkFrame の平均は 61.64 B から 59.47 B に減りましたが、最大は 173 B（値 148 B + フレーム構成 25 B）のままでした。

**複数モデル。** 誤差制限付きポーズまたは Bounded Compact 配列では、Model に加えて **Alternatives** に最大 3 個の異なるモデルを指定できます。関節順または配列サイズ、範囲とフィールド設定を合わせます。送信前に受信側にも同じモデル一式を導入し、シェーダーレイアウトを再生成してください。**Selection Interval** の既定値は 30 回です。選択中のモデルが予算を超える場合も再探索します。毎回比較するには 1 を指定します。間隔を長くすると CPU 負荷は下がりますが最大サイズは保証されません。バイト制限は別に設定します。[ダンスでの比較](Validation~/Results.md#model-selection)

Adaptive のポーズが指定したパケット上限に収まらない場合、FitBudget を試します。追加の CPU 負荷は失敗時だけです。対応する通常の Unity 送信側で **Network → Fit Remaining Payload** を有効にすると、残り容量に収まらないフィールドを一つだけ小さい予算で再試行します。初期値はオフです。[実測値](Validation~/Results.md#shared-payload-retry)を参照してください。

**ANDC > Profile Analyzer** がある場合、**TSMP NetworkFrame (one field)** を選びます。ポーズ値 166 B には上限 160 B、数値 148 B には 141 B を指定します。単一フィールドの構成 25 B とポーズ 6 B または数値 7 B を加えて比較します。基準ポーズは Hips の回転 1 個とルートモーション全体を含みます。映像フレーム全体や他フィールドとの競合の再現ではありません。Q8 は先頭モデルのインポーターと合わせます。この設定ではアダプターの FitBudget 再試行が有効です。

## 受信環境

通常の Unity から送る**圧縮済みの値**を対象にしています。

| データ | Unity CPU | Udon CPU | GPU |
| --- | --- | --- | --- |
| TransSync | 対応 | 非対応 | `TSMPTryGetANDCField` |
| Humanoid Pose | 対応 | 非対応 | TSMP GPU Skin |
| Transform Array | 対応 | 非対応 | 独自シェーダー |
| Blend Shapes | 対応 | 非対応 | 独自シェーダー |

Udon スクリプトから直接読む値は送信側を **None** にします。標準の GPU ブレンドシェイプリーダーも標準形式だけに対応しています。シェーダーで受信するにはデコーダーの **Shader Channel** を有効にし、対応するリーダーを使います。TSMP GPU Skin でプロファイル、ルート空間、送信 ID、チャンネルを合わせ、モデル・許容誤差・ルート空間を変更したら再ベイクします。ポーズシェーダーには Shader Model 4.5 が必要です。

## 転送サイズと CPU コスト

[測定条件](Validation~/Results.md#cpu-and-payload-measurements)：Windows、Unity 2022.3.22f1 エディター、D3D11、**Always**。128 フレームのウォームアップ後に 4,096 フレームを測定しました。入力は正弦・余弦で動く位置 32 個、三つごとにオンになるフラグ 128 個、毎回増えるキューです。

| 方式 | バイト/フレーム | 構築・確定の平均 | 解析・適用の平均 |
| --- | ---: | ---: | ---: |
| Standard | 555 | 7.01 µs | 29.25 µs |
| ANDC | 327 | 15.59 µs | 34.66 µs |

NetworkFrame 全体のバイト数は 41% 減りましたが、CPU 時間は増えました。入力生成、描画、GPU 読み戻し、ネットワーク遅延は含みません。映像ビットレートの削減率ではありません。上の例と計測用スキーマは容量が異なるので混在させず、再現には [FieldBenchmark.Run](Validation~/Assets/Editor/FieldBenchmark.cs) を使います。

## バイト形式とシェーダー

プロバイダー ID は `com.kibalab.andc`、形式 ID は `0x43444E41` です。複数バイトの値はリトルエンディアンです。

- **フィールド**: NetworkFrame 1.1 の型 16 は `originalType:u8 | 80 01 41 4E 44 43 | ANDC frame` です。`MaxBytes` は先頭の 7 バイトを含み、外側の変数ヘッダーを除きます。1 フィールドにつき 1 列です。既定の容量は配列 256 要素、または文字列配列の区切り情報を含む UTF-8 1,024 バイトです。真偽値、整数、バイト、文字列は可逆です。数値の誤差はプロファイルと正のフィールド上限のうち小さい方を使います（回転は度）。`MaxError = 0` または `Lossless = true` なら元の値を保持します。
- **ポーズ**: `80 01 41 4E 44 43` の直後に Bounded Compact/2 パケットが続きます。Hips はローカルなら Animator 基準、ワールドなら絶対座標です。他の関節はモデル順に実際の親を基準にした回転を格納します。通常形式に戻る場合は pose v4 です。
- **配列**: 同じ 6 バイトの後に `<field key>.0`、`.1` の順で GPU 用の ANDC 列が続きます。`blendshapes.packed` はインデックスと重み（0～100）を最大 255 個、`transforms.local` は対象順に位置、回転、スケールを格納します。独自の列にはコンポーネントごとに `ArrayStream` を作り、プロファイルや列を変更するときに破棄します。

[TSMPANDC.cginc](Packages/com.kibalab.tsmp.compression.andc/Shaders/TSMPANDC.cginc) を ANDC ファイルより先に読み込みます。`_ANDCSchema` にはフィールドなら `profile.CreateShaderLayout(descriptor)`、ポーズ・配列なら `ANDCShaderLayout.Create(schema)` を設定します。チャンネル番号は 0 から始まります。

- `TSMPTryGetANDCField(channel, id, hash, expectedType, field)` で検証してから `ANDCTryRead` または `ANDCTryReadBits` で読み取ります。通常形式は別途処理します。
- `TSMPTryGetANDC(channel, id, hash, frame)` はポーズと配列の CRC も検証します。列の選択には `ANDCTryField` を使います。`TSMPANDCTryOpen` 単体では CRC を検証しません。
- 頂点ごとではなく、パケットごとに 1 回検証します。単独の `_ANDCPacket` リーダーとアトラスリーダーは同一パスで併用しないでください。[シェーダー](Validation~/Assets/FieldProbe.shader) · [レイアウト](Validation~/Assets/Editor/PaletteProbe.cs)

## 開発とコントリビューション

[検証プロジェクト](Validation~/Packages/manifest.json)のローカルパスを合わせます。[バイト形式、シェーダー API、Unity の検証コマンド](README.md#development)は英語版を参照してください。問題の報告には環境、バージョン、両側の設定と最小再現例を添えてください。圧縮の変更では同じ入力で変更前後のサイズ、時間、誤差を比較します。

PowerShell でリポジトリのルートに移動し、`$unity` に Unity 2022.3.22f1 の実行ファイルを指定します。次のコマンドは GPU が必要で、再生モードの終了時にエディターも終了します。

```powershell
$project = (Resolve-Path './Validation~').Path
& $unity -batchmode -force-d3d11 -projectPath $project -executeMethod FieldProbe.Run -logFile "$project/fields.log"
```

15 種類のフィールドと Luma4 の往復を検証します。`FieldBenchmark.Run` と `FieldBuild.Run` では `-quit` を追加します。ビルド後は `Validation~/Logs/FieldPlayer/Probe.exe` を `-batchmode -force-d3d11 -logFile <絶対パス>` で起動し、終了コード 0 と `ANDC Player passed` を確認します。[追加の SDK 検証](README.md#development) · [検証結果](Validation~/Results.md)

[MIT ライセンス](LICENSE.md) © 2026 KIBA_Labs.
