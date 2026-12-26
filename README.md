# AssetRipper for Android

[AssetRipper](https://github.com/AssetRipper/AssetRipper)를 안드로이드 앱으로 포팅한 비공식 프로젝트입니다. PC 없이 휴대폰에서 Unity 게임 파일을 열고, 미리 보고, Unity 프로젝트나 일반 에셋으로 내보낼 수 있습니다.

## 설치

[Releases](../../releases)에서 `AssetRipper-android-*.apk`를 받아 설치합니다.

* Android 8.0(API 26) 이상, 64비트 기기(arm64-v8a, x86_64)
* 처음 실행할 때 **모든 파일에 대한 접근** 권한을 허용해야 게임 파일을 읽고 결과를 저장할 수 있습니다.

## 사용법

1. **File → Open File / Open Folder**에서 APK, AssetBundle 또는 게임 폴더를 선택합니다.
2. **View Loaded Files**에서 에셋을 확인합니다. 개별 저장 파일은 `Download/AssetRipper`에 저장됩니다.
3. **Export → Export all files**에서 폴더를 선택하고 내보냅니다. 비어 있지 않은 폴더를 고르면 기존 내용이 삭제되므로 **Create Subfolder**를 켜는 것이 안전합니다.

작업은 앱을 벗어나도 계속되며, 알림의 **종료** 버튼으로 중단할 수 있습니다.

## 암호화된 번들 열기

파일을 열기 전에 **Settings**의 **복호화**(Decryption) 항목에 값을 입력하고 저장합니다. 이미 파일을 열었다면 **File → Reset**을 누른 뒤에 바꿀 수 있습니다.

| 항목 | 용도 |
| --- | --- |
| UnityCN 키 | 중국판 Unity의 AssetBundle 암호화. 문자 16자 또는 16진수 32자리 |
| 건너뛸 바이트 수 | 번들 앞에 붙은 가짜 헤더의 크기 |
| XOR 키, XOR 적용 길이 | 번들 전체 또는 앞부분에 적용된 XOR. 건너뛴 바이트 다음부터 적용 |

키는 앱에 들어 있지 않으며 직접 알아내야 합니다. **Save Settings to Disk**를 켜면 키도 앱의 설정 파일에 저장됩니다. 로그에는 키를 남기지 않습니다. 게임이 자체적으로 만든 다른 암호화는 지원하지 않습니다.

## 알려진 제한

* 게임 전체를 메모리에 올리므로 큰 게임은 메모리 부족으로 종료될 수 있습니다.
* Android 11 이상에서는 시스템 제한 때문에 다른 앱의 `Android/data`, `Android/obb` 폴더를 직접 열 수 없습니다.

## 구조

원본의 웹 서버(ASP.NET Core)를 앱 프로세스 안에서 실행하고 WebView로 표시합니다. 서버는 `127.0.0.1`에서만 열리며, 다른 앱이 접근하지 못하도록 실행할 때마다 새로 만드는 토큰을 요구합니다.

| 경로 | 내용 |
| --- | --- |
| `Source/AssetRipper.GUI.Android` | 안드로이드 앱 |
| `Source/AssetRipper.GUI.Web/HostIntegration.cs` | 앱과 웹 서버를 연결하는 확장 지점 |
| `scripts/build-apk.sh` | APK 빌드 |
| `scripts/smoke-test.sh` | 에뮬레이터 테스트 |

나머지 소스는 AssetRipper [`d9645a4`](https://github.com/AssetRipper/AssetRipper/commit/d9645a4eace5bc58a7c880f8175dd209963aee09)에서 가져왔습니다.

## 빌드

.NET 11 SDK, JDK 21, Android SDK(플랫폼 37), NDK 27이 필요합니다.

```bash
dotnet workload install android
export ANDROID_HOME=/path/to/android-sdk ANDROID_NDK_HOME=/path/to/ndk
Source/AssetRipper.GUI.Android/build-native.sh
scripts/build-apk.sh 1.0.0 dist
```

## 릴리즈

`main`에 푸시하면 GitHub Actions가 테스트를 실행하고, [semantic-release](https://semantic-release.gitbook.io/)가 [Conventional Commits](https://www.conventionalcommits.org/) 메시지로 버전을 정해 APK를 릴리즈합니다.

에뮬레이터 테스트는 기본으로 실행하지 않습니다. 실행하려면 **Actions → CI → Run workflow**에서 **Run the emulator test**를 켭니다. 이 테스트가 실패하면 릴리즈하지 않습니다.

| 커밋 | 버전 |
| --- | --- |
| `fix: ...` | 1.0.0 → 1.0.1 |
| `feat: ...` | 1.0.0 → 1.1.0 |
| `feat!: ...` 또는 `BREAKING CHANGE:` | 1.0.0 → 2.0.0 |

### 서명 키

릴리즈하려면 서명 키를 저장소의 **Settings → Secrets and variables → Actions**에 등록해야 합니다. 등록하지 않으면 릴리즈 작업이 중단됩니다. 이미 키가 있으면 `keytool` 단계는 건너뜁니다. 키를 잃어버리면 기존 앱에 업데이트를 배포할 수 없으므로 따로 백업하세요.

```bash
keytool -genkeypair -v -keystore release.keystore -alias assetripper -keyalg RSA -keysize 4096 -validity 10000
base64 -w0 release.keystore
```

| Secret | 값 |
| --- | --- |
| `ANDROID_KEYSTORE_BASE64` | 위 `base64` 명령의 출력 |
| `ANDROID_KEYSTORE_PASSWORD` | 키 저장소 비밀번호 |
| `ANDROID_KEY_ALIAS` | 키 별칭(위 예시에서는 `assetripper`) |
| `ANDROID_KEY_PASSWORD` | 키 비밀번호(저장소 비밀번호와 같으면 생략) |

## 라이선스

원본과 같은 [GNU General Public License v3.0](LICENSE.md)을 따릅니다. 이 프로젝트는 AssetRipper 팀이나 Unity Technologies와 관련이 없습니다.

---

아래는 원본 README입니다.

# AssetRipper

[![](https://img.shields.io/github/downloads/AssetRipper/AssetRipper/total.svg)](https://github.com/AssetRipper/AssetRipper/releases)
[![](https://img.shields.io/github/downloads/AssetRipper/AssetRipper/latest/total.svg)](https://github.com/AssetRipper/AssetRipper/releases/latest)
[![](https://img.shields.io/github/v/release/AssetRipper/AssetRipper)](https://github.com/AssetRipper/AssetRipper/releases/latest)
[![](https://weblate.samboy.dev/widgets/assetripper/-/gui/svg-badge.svg)](http://weblate.samboy.dev/engage/assetripper/)

AssetRipper is a powerful tool for analyzing Unity game files. For example, it enables game developers to:

* Find dependency assets that were accidentally included in their game
* Convert their assets into the native Unity engine format
* Identify code that could not be inlined or trimmed from their build
* Find broken asset references that would cause issues in their game

AssetRipper supports global Unity versions from `3.5.0` to `6000.4.X`. However, support quality may vary slightly for different Unity versions.

[Downloads](https://assetripper.com/download.html)

## Premium Edition

There is a premium edition of AssetRipper. This edition includes additional [features and improvements](https://assetripper.com/premium/features/).

## Tips

If you find this tool useful, please consider [tipping](https://assetripper.com/premium/get/) to support development and gain access to [AssetRipper Premium](https://assetripper.com/premium/features/).

## Discord [![](https://img.shields.io/discord/867514400701153281?color=blue&label=AssetRipper)](https://discord.gg/XqXa53W2Yh)

The development of this project has a dedicated [Discord server](https://discord.gg/XqXa53W2Yh).

## Legal Disclaimers

* AssetRipper is licensed under the [GNU General Public License v3.0](LICENSE.md).
* AssetRipper is not sponsored by or affiliated with Unity Technologies or its affiliates.
* "Unity" is a registered trademark of Unity Technologies or its affiliates in the U.S. and elsewhere.
