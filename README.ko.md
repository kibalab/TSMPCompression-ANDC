# TSMP Compression ANDC

[English](README.md) · [한국어](README.ko.md) · [日本語](README.ja.md)

TSMP가 텍스처를 만들기 전에 선택한 필드, Transform 배열, 휴머노이드 포즈를 [ANDC](https://github.com/kibalab/ANDC)로 압축합니다. 인코더와 영상 코덱을 바꾸지 않고도 같은 프레임에 더 많은 값을 넣을 수 있습니다. 압축하지 않은 필드도 함께 전송할 수 있습니다.

[설치](https://kibalab.github.io/TSMP-Core/ko/getting-started/installation/?platform=unity) · [압축 설정](https://kibalab.github.io/TSMP-Core/ko/guides/compression/?platform=unity) · [ANDC 매뉴얼](https://kibalab.github.io/ANDC/ko/) · [릴리즈](https://github.com/kibalab/TSMPCompression-ANDC/releases) · [이슈](https://github.com/kibalab/TSMPCompression-ANDC/issues)

## 설치

Unity 2022.3에서 [TSMP Core 1.3.0](https://github.com/kibalab/TSMP-Core/releases/tag/v1.3.0)과 [Luma4](https://github.com/kibalab/TSMPCodec-Luma4) 같은 코덱을 설치합니다. 이 어댑터는 영상 코덱이 아닙니다.

- **[VPM](https://vpm.kiba.red/) 또는 UPM 레지스트리**: Core 1.3.0과 코덱을 설치합니다. Core는 어댑터 0.2.0을, 어댑터는 ANDC 0.3.0을 요청합니다. VPM에서는 최소 버전이고 UPM에서는 지정 버전입니다. 예전에 직접 고정한 버전이 있다면 함께 올리거나 고정을 해제하세요.
- **로컬 UPM**: 프로젝트의 `Packages/manifest.json`에 [네 패키지 경로](https://kibalab.github.io/TSMP-Core/ko/getting-started/installation/?platform=unity#package-installation)를 한 번에 추가하세요.

**수신측부터 업데이트하세요.** 구형 디코더는 압축된 필드 하나만 있어도 프레임 전체를 거부할 수 있습니다. 새 포즈 형식을 보내기 전에 수신 셰이더도 다시 빌드하세요.

## 학습 없이 필드 압축하기

일반 Unity 프로젝트에서 양쪽에 `StageLightSync.cs`를 추가합니다. 어셈블리 참조는 `K13A.TSMP.Core`만 필요합니다. 클래스의 공급자 ID로 ANDC를 선택합니다.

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

1. 표준 TSMP 송수신이 되는 상태에서 양쪽 컴포넌트의 **Network ID**를 맞춥니다. **Compression > Default (ANDC)**를 유지하고 양쪽에서 **Apply Setup**을 실행합니다.
2. 송신측만 **Send Demo**를 켜고 비교를 위해 **Send Mode > Always**를 선택합니다. 수신측은 **Discrete**로 설정하고 **Preview**에 빈 자식 오브젝트를 연결합니다.
3. Play Mode에서 자식이 반지름 1인 원을 그리는지, `cue`가 증가하는지, `flags`가 세 칸마다 켜지는지 확인합니다. 위치의 허용 오차는 축별 0.0005입니다. 플래그는 무손실이며 `cue`는 표준 형식입니다.
4. 입력과 전송 주기를 유지한 채 송신측만 **Compression > None**으로 바꿔 **Payload Bytes**를 비교합니다. `OnTSMPVariableReceived`는 필드 하나가 복원될 때마다 호출됩니다.

## 프로필과 대체 전송

상관관계가 있는 숫자 배열에는 **ANDC Fields** 에셋을 만들고 **Model**에 학습한 벡터 모델을 지정하세요. 송수신 양쪽 필드에 같은 프로필을 사용하고 학습 순서, 범위와 오차 한도를 맞추세요. 필드 용량을 생략하면 모델에서 원소 수를 구합니다. 용량이나 회전 타입이 맞지 않으면 거부됩니다. Standard 형식은 전체 길이에서만 모델을 쓰고 짧은 배열은 일반 패킹을 사용할 수 있습니다. 단일 값과 무손실 필드는 모델을 쓰지 않습니다. 설정 변경 후 셰이더 레이아웃도 다시 생성하세요.

**Compression > New**에서 프로필을 만듭니다. **Field Compression**에서 **Inherit**은 컴포넌트 설정을 상속하고, **None**은 해당 필드만 압축에서 제외합니다. 같은 에셋을 공유하면 모든 사용처에 변경이 적용됩니다. 코드로 바꾼 뒤에는 `Invalidate()`를 호출하세요.

| 대상 | 프로필 | 맞춰야 할 설정 |
| --- | --- | --- |
| `[TransSync, Compressable]` | ANDC | 기존 15개 타입, 키, 용량, 정밀도 |
| 블렌드셰이프 | ANDC Array Compression | 인덱스와 가중치 범위. 수신측 선택 목록으로 한 번 더 제한 |
| 로컬 Transform 배열 | ANDC Array Compression | 대상 순서, 부모 좌표계, 위치·회전·스케일 정밀도 |
| 휴머노이드 | ANDC Pose Compression | 같은 [AND2 모델](https://kibalab.github.io/ANDC/ko/training/), 관절, 계층, 기준 자세, 루트 공간, 각도 한도. 리타기팅 없음 |

배열과 포즈는 **Automatic Budget**, 필드는 **Byte Limit = 0**으로 시작하세요. 제한은 압축 헤더를 포함합니다. **Fallback to Standard**를 켜면 다음처럼 동작합니다.

- 일반 필드와 배열은 압축이 실패하거나 용량이 줄지 않을 때 표준 형식을 시도합니다.
- 포즈는 압축이 성공하면 더 크더라도 그대로 전송합니다. 제한 초과 등으로 실패할 때만 표준 v4를 시도합니다.

대체 전송을 끄거나 표준 형식도 제한을 넘으면 해당 값은 이번 전송에서 빠집니다. 다른 필드는 계속 보낼 수 있습니다. 압축 전용 셰이더라면 대체 전송을 끄거나 두 형식을 모두 읽도록 구현하세요.

길이가 고정된 배열은 양쪽에서 **Layout → Bounded Compact**를 선택하세요. ANDC Compact/2를 사용해 [128채널 시험](Validation~/Results.md#numeric-field-measurements)에서 매번 12 B를 절약했습니다. 해당 모델의 범위가 0~1이고 오차가 0.002면 패킹 141 B와 헤더 7 B에 필드 예산 148 B가 필요합니다. 원본 대체 전송까지 가능한 예산은 아닙니다. 길이가 변하면 기본값인 Standard를 사용하세요. 수신 측은 다른 스키마를 거부합니다.

**8비트 보정 옵션.** 먼저 수신 CPU 코드와 셰이더를 ANDC 0.3.0으로 갱신하고 다시 빌드하세요. 송신 측 필드 프로필이 아니라 숫자 ANDV 임포터에서 **Quantize Corrections**를 켭니다. 기본은 꺼짐입니다. 조건을 충족한 Bounded Compact 배열에 [제어값 28](https://kibalab.github.io/ANDC/ko/packets/#numeric-corrections)을 허용하며 회전에는 적용하지 않습니다. 같은 시험에서 NetworkFrame 평균은 61.64 B에서 59.47 B로 줄었지만 최대는 173 B(값 148 B + 프레임 구성 25 B)였습니다.

**복수 모델.** 오차 제한 포즈 또는 Bounded Compact 배열의 Model 외에 **Alternatives**에 서로 다른 모델을 최대 3개 추가할 수 있습니다. 관절 순서 또는 배열 크기, 범위와 필드 설정을 맞추세요. 송신 전에 수신 측에도 같은 모델 세트를 설치하고 셰이더 레이아웃을 다시 생성하세요. **Selection Interval**은 기본 30회이며 선택된 모델이 예산을 초과하면 그 전에도 다시 탐색합니다. 매번 비교하려면 1로 설정하세요. 간격을 늘리면 CPU 비용이 줄지만 최대 크기가 보장되지는 않습니다. 바이트 제한은 별도로 설정하세요. [댄스 비교 결과](Validation~/Results.md#model-selection)

Adaptive 포즈가 지정한 패킷 상한을 넘으면 포기하기 전에 FitBudget을 시도합니다. 실패한 경우에만 CPU 비용이 추가됩니다. 이 기능을 지원하는 일반 Unity 송신기에서 **Network → Fit Remaining Payload**를 켜면 프레임 잔여 공간을 초과한 필드 하나를 더 작은 예산으로 재시도합니다. 기본은 꺼짐입니다. [측정 결과](Validation~/Results.md#shared-payload-retry)를 참고하세요.

**ANDC > Profile Analyzer**가 있으면 **TSMP NetworkFrame (one field)**을 선택하세요. 포즈 값 166B에는 패킷 제한 160B, 숫자 값 148B에는 141B를 입력합니다. 비교에는 단일 필드 구성 25B와 포즈 6B 또는 숫자 7B가 추가됩니다. 기준 포즈는 Hips 회전 하나와 전체 루트 모션을 포함합니다. 비디오 프레임 전체나 다른 필드와의 경쟁을 모사하지는 않습니다. Q8은 기본 모델의 임포터 설정과 맞추세요. 프리셋은 어댑터의 FitBudget 재시도를 켭니다.

## 수신 호환성

일반 Unity가 송신하는 **압축된 값** 기준입니다.

| 데이터 | Unity CPU | Udon CPU | GPU |
| --- | --- | --- | --- |
| TransSync | 지원 | 미지원 | `TSMPTryGetANDCField` |
| Humanoid Pose | 지원 | 미지원 | TSMP GPU Skin |
| Transform Array | 지원 | 미지원 | 사용자 셰이더 |
| Blend Shapes | 지원 | 미지원 | 사용자 셰이더 |

Udon 스크립트에서 직접 읽는 값은 송신측을 **None**으로 설정하세요. 기본 GPU 블렌드셰이프 리더도 표준 형식만 읽습니다. 셰이더 수신은 디코더의 **Shader Channel**을 켜고 호환 리더를 사용합니다. TSMP GPU Skin에서 프로필, 루트 공간, 송신 ID, 채널을 맞추고 모델·허용 오차·루트 공간이 바뀌면 다시 베이크하세요. 포즈 셰이더에는 Shader Model 4.5가 필요합니다.

## 전송 크기와 CPU 비용

[측정 조건](Validation~/Results.md#cpu-and-payload-measurements): Windows, Unity 2022.3.22f1 에디터, D3D11, **Always**, 준비 128프레임 후 4,096프레임. 사인·코사인으로 움직이는 위치 32개, 세 칸마다 참인 플래그 128개, 매번 증가하는 큐를 사용했습니다.

| 방식 | 프레임당 바이트 | 생성·확정 평균 | 해석·적용 평균 |
| --- | ---: | ---: | ---: |
| Standard | 555 | 7.01 µs | 29.25 µs |
| ANDC | 327 | 15.59 µs | 34.66 µs |

전체 NetworkFrame의 바이트 수가 41% 감소한 대신 CPU 시간이 늘었습니다. 입력 생성, 렌더링, GPU 읽기, 네트워크 시간은 제외합니다. 영상 비트레이트 절감률이 아닙니다. 위 예제와 측정용 스키마의 용량이 다르므로 섞지 말고, 재현에는 [FieldBenchmark.Run](Validation~/Assets/Editor/FieldBenchmark.cs)을 사용하세요.

## 바이트 형식과 셰이더

공급자 ID는 `com.kibalab.andc`, 형식 ID는 `0x43444E41`입니다. 여러 바이트로 된 값은 리틀 엔디언입니다.

- **필드**: NetworkFrame 1.1 타입 16은 `originalType:u8 | 80 01 41 4E 44 43 | ANDC frame`입니다. `MaxBytes`는 앞의 7바이트를 포함하고 외부 변수 헤더는 제외합니다. 필드 하나당 열 하나입니다. 기본 용량은 배열 원소 256개 또는 문자열 배열 구분 정보를 포함한 UTF-8 1,024바이트입니다. 불리언, 정수, 바이트, 텍스트는 무손실입니다. 수치 오차는 프로필 한도와 양수인 필드 한도 중 작은 값으로 제한합니다(회전은 도 단위). `MaxError = 0`이나 `Lossless = true`면 원본을 보존합니다.
- **포즈**: `80 01 41 4E 44 43` 뒤에 Bounded Compact/2 패킷이 옵니다. Hips는 로컬이면 Animator 기준, 월드면 절대 좌표입니다. 다른 관절은 모델 순서대로 실제 부모 기준 회전을 담습니다. 일반 전송으로 돌아가면 pose v4를 사용합니다.
- **배열**: 같은 6바이트 뒤에 `<field key>.0`, `.1` 순서의 GPU용 ANDC 열이 옵니다. `blendshapes.packed`는 인덱스와 가중치(0~100)를 최대 255개, `transforms.local`은 대상 순서대로 위치·회전·스케일을 담습니다. 직접 열을 정의하면 컴포넌트마다 `ArrayStream`을 만들고 프로필 또는 열을 바꿀 때 해제하세요.

[TSMPANDC.cginc](Packages/com.kibalab.tsmp.compression.andc/Shaders/TSMPANDC.cginc)를 ANDC 파일보다 먼저 포함하세요. `_ANDCSchema`에는 필드라면 `profile.CreateShaderLayout(descriptor)`, 포즈·배열이라면 `ANDCShaderLayout.Create(schema)`를 연결합니다. 채널 번호는 0부터 시작합니다.

- `TSMPTryGetANDCField(channel, id, hash, expectedType, field)`로 필드를 검증한 뒤 `ANDCTryRead` 또는 `ANDCTryReadBits`로 읽습니다. 일반 형식은 별도 처리합니다.
- `TSMPTryGetANDC(channel, id, hash, frame)`은 포즈와 배열의 CRC까지 검사합니다. 열은 `ANDCTryField`로 고릅니다. `TSMPANDCTryOpen`만으로는 CRC를 확인하지 않습니다.
- 정점마다 검증하지 말고 패킷마다 한 번 검증하세요. 같은 패스에서 독립형 `_ANDCPacket` 리더와 아틀라스 리더를 섞지 마세요. [셰이더](Validation~/Assets/FieldProbe.shader) · [레이아웃](Validation~/Assets/Editor/PaletteProbe.cs)

## 개발 및 기여

[검증 프로젝트](Validation~/Packages/manifest.json)의 로컬 패키지 경로부터 맞추세요. 이슈에는 환경과 버전, 양쪽 프로필, 최소 재현 예제를 첨부해 주세요. 압축 변경은 동일 입력에서 전후 크기·시간·오차를 비교하세요.

PowerShell에서 저장소 루트로 이동하고 `$unity`에 Unity 2022.3.22f1 실행 파일 경로를 지정합니다. 아래 명령은 GPU가 필요하며 재생 모드 종료 시 에디터도 종료합니다.

```powershell
$project = (Resolve-Path './Validation~').Path
& $unity -batchmode -force-d3d11 -projectPath $project -executeMethod FieldProbe.Run -logFile "$project/fields.log"
```

필드 15종과 Luma4 왕복을 검사합니다. `FieldBenchmark.Run`, `FieldBuild.Run`에는 `-quit`을 추가합니다. 빌드 후 `Validation~/Logs/FieldPlayer/Probe.exe`를 `-batchmode -force-d3d11 -logFile <절대 경로>`로 실행해 종료 코드 0과 `ANDC Player passed`를 확인합니다. [추가 SDK 검증](README.md#development) · [검증 결과](Validation~/Results.md)

[MIT 라이선스](LICENSE.md) © 2026 KIBA_Labs.
