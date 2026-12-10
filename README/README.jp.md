# SteamVR_tools

SteamVR の PICO Connect を有効/無効に切り替える、Windows 用の小さなタスクトレイ常駐ツールです。Pico と Bigscreen Beyond を使い分けるときに、設定を手で編集する手間をなくします。

English: [README.md](../README.md)

## 仕組み

- **Pico モード**: PICO Connect が有効で、Beyond 用ドライバー(`driver_BeyondEyetracking`、`driver_BeyondSteamVR`)が無効な状態。
- **Beyond モード**: PICO Connect が無効(`steamvr.vrsettings` の `driver_pico` に `"enable": false` がある)で、Beyond 用ドライバーの `enable` キーが無い(無効にされていない)状態。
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

## 配布用の単体exe

```
dotnet publish src/SteamVRTools.App -p:PublishProfile=win-x64
```

`publish/win-x64/SteamVRTools.App.exe`(約50 MB)ができます。.NETランタイムと `openvr_api.dll` を中に含むので、配布先のPCに.NETを入れる必要はありません。このファイル1つをGitHubのReleasesに置きます。

## トラッキング確認(作業中)

`src/SteamVRTools.Tracking` は計測用の別ウィンドウです。歩いた軌跡(機器ごとに色分け)、追跡が切れた場所の赤い×(最後に正常だった位置)、ベースステーションの位置と向き、SteamVRのプレイエリア(ルームセットアップ済みならシャペロンの境界)を3Dで描きます。右ドラッグで回転、ホイールで拡大縮小、「斜め」「真上」「真横」ボタンで視点を切り替えます。[issue #3](https://github.com/takarea-server/SteamVR_tools/issues/3)(部屋のどこでLighthouseの追跡が効くかを調べるツール)の最初の段階です。

メインウィンドウまたはトレイメニューの「トラッキング計測を開く」で開きます。閉じるとSteamVRとの接続を切り、記録もすべて破棄します。

- SteamVRにバックグラウンドアプリとして接続します。SteamVRを自分から起動することはありません。起動していなければ2秒ごとに再接続を試みます。
- 接続済み・姿勢が有効・追跡状態が `Running_OK` のときだけ **OK** です。NGの間の座標は使いません。
- 記録の開始・停止はこのウィンドウからだけ行います。停止しても軌跡は残り、「リセット」(確認あり)で消えます。記録する機器は全部か選択かを選べます。図に表示する機器も別に選べます(隠しても記録は続きます)。
- OK率は機器ごとと全体で表示します。
- 「保存...」で記録をCSVに保存します(`time_s,event,serial,kind,ok,x,y,z,fx,fy,fz`。NGの行は座標を空欄にします)。「比較を読込...」で保存したCSVを1つ以上読み込み、ファイルごとに1色の点線で重ねて表示します。例えば、ベースステーションAだけ・Bだけの電源を入れて1回ずつ記録し、両方を読み込むと、どちらがどこをカバーしているかが分かります。
- 未保存の記録があるときは、ウィンドウを閉じる前(アプリの終了時も)に保存するか確認します。
- Valve公式のOpenVR v2.15.6(`openvr_api.cs` と64bit版 `openvr_api.dll`、BSD-3-Clause)を `src/SteamVRTools.Tracking/OpenVR/` に置いています。このDLLのため、アプリは64bit版のみです。

## クレジット・サードパーティ製品の表記

- アプリには **クレジット** ウィンドウがあります(メイン画面の「クレジット」ボタン、またはトレイのメニュー)。MITライセンス、サードパーティ製品の表記、商標の表記を表示します。
- サードパーティ製品のライセンス全文は [THIRD_PARTY_NOTICES.txt](../THIRD_PARTY_NOTICES.txt) にあります。同じ内容を exe に埋め込んであり、クレジットウィンドウにも表示します。
- 同梱しているもの: OpenVR(Valve Corporation、BSD-3-Clause)と .NET ランタイム(MIT、.NET Foundation and Contributors)。そのほか .NET に含まれるサードパーティ製品も、`THIRD_PARTY_NOTICES.txt` に列挙しています。
- リリースを作るときは、`THIRD_PARTY_NOTICES.txt` を exe と一緒に添付してください。表記を exe 以外のファイルとしても配布できます。
- SteamVR、PICO、Bigscreen Beyond は各社の商標です。SteamVR Tools は非公式のツールです。

## 状況

第1段階(モード切り替え)は実装済みです。設計と未確認の事項(例: Beyond 2e のために PICO Connect 以外に切り替えが必要か)は [docs/design.md](../docs/design.md) を参照してください。
