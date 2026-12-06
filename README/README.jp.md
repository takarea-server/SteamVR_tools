# SteamVR_tools

SteamVR の PICO Connect を有効/無効に切り替える、Windows 用の小さなタスクトレイ常駐ツールです。Pico と Lighthouse 方式の HMD(Bigscreen Beyond など)を使い分けるときに、設定を手で編集する手間をなくします。

English: [README.md](../README.md)

## 仕組み

- **Pico モード**: PICO Connect が有効な状態(`driver_pico` に `"enable": false` が無い)。
- **Lighthouse モード**: PICO Connect が無効な状態(`steamvr.vrsettings` の `driver_pico` に `"enable": false` がある)。
- SteamVR の起動中に切り替えると、確認ダイアログが出ます。**再起動**(SteamVR を終了 → 設定を書き換え → 再起動)、**手動でやる**(設定だけ書き換え)、**キャンセル**から選びます。
- 書き換える前に `steamvr.vrsettings` を毎回バックアップ(直近5世代)し、書き込みに失敗したら元に戻します。
- Steam のインストール先はレジストリから自動検出します。見つからないときだけ、フォルダを選ぶ画面が出ます(一度選べば保存されます)。

## ビルドと実行

Windows と .NET 10 SDK が必要です。

```
dotnet build
dotnet test
dotnet run --project src/SteamVRTools.App
```

設定とバックアップは `%APPDATA%\SteamVRTools\` に保存されます。

## トラッキング確認(作業中)

`src/SteamVRTools.Tracking` は、全機器の位置と追跡状態を1秒に10回更新して一覧表示する別ウィンドウです。[issue #3](https://github.com/takarea-server/SteamVR_tools/issues/3)(部屋のどこでLighthouseの追跡が効くかを調べるツール)の最初の段階です。

メインウィンドウまたはトレイメニューの「トラッキング計測を開く」で開きます。閉じるとSteamVRとの接続を切り、記録もすべて破棄します。

- SteamVRにバックグラウンドアプリとして接続します。SteamVRを自分から起動することはありません。起動していなければ2秒ごとに再接続を試みます。
- 接続済み・姿勢が有効・追跡状態が `Running_OK` のときだけ **OK** です。括弧付きの座標は信用できない値です。
- 最後の列は今のOK/NGが何秒続いているかです。機器を覆ってからNGになるまでの時間を測れます。
- Valve公式のOpenVR v2.15.6(`openvr_api.cs` と64bit版 `openvr_api.dll`、BSD-3-Clause)を `src/SteamVRTools.Tracking/OpenVR/` に置いています。このDLLのため、アプリは64bit版のみです。

## 状況

第1段階(モード切り替え)は実装済みです。設計と未確認の事項(例: Beyond 2e のために PICO Connect 以外に切り替えが必要か)は [docs/design.md](../docs/design.md) を参照してください。
