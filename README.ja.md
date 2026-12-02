<div align="center">

<img src="pkg/Assets/Square150x150Logo.png" width="96" alt="AmazonMusic SMTC Bridge のアイコン">

# AmazonMusic SMTC Bridge

**Amazon Music の曲情報を、Windows のメディアコントロールにきちんと届けます。**<br>
Windows のメディア表示、FluentFlyout、Last.fm のスクロブラーなどで、曲名・アルバム・ジャケット・再生バーが表示されるようになります。

[![最新リリース](https://img.shields.io/github/v/release/Fuku856/Amazon-Music-SMTC-Bridge)](https://github.com/Fuku856/Amazon-Music-SMTC-Bridge/releases/latest)
[![ダウンロード数](https://img.shields.io/github/downloads/Fuku856/Amazon-Music-SMTC-Bridge/total)](https://github.com/Fuku856/Amazon-Music-SMTC-Bridge/releases)
[![License: MIT](https://img.shields.io/github/license/Fuku856/Amazon-Music-SMTC-Bridge)](LICENSE)
![Windows 10 | 11](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6)

[English](README.md) | **日本語**

[**ダウンロード**](https://github.com/Fuku856/Amazon-Music-SMTC-Bridge/releases/latest) ·
[初期設定](#メディアアプリの設定) ·
[よくある質問](#トラブルシューティング) ·
[不具合の報告](https://github.com/Fuku856/Amazon-Music-SMTC-Bridge/issues)

</div>

---

## どんなアプリ？

Windows 版 Amazon Music は、再生中の曲の情報をほとんど Windows に渡していません。そのため
メディア表示に曲名もジャケットも出ず、再生バーは `0:00` のまま動かず、
[Pano Scrobbler](https://github.com/kawaiiDango/pano-scrobbler) などのスクロブラーは何もスクロブルできません。

| | Amazon Music 単体 | このアプリを使うと |
|---|:-:|:-:|
| 曲名 | ❌（ほぼ空） | ✅ |
| アーティスト | ✅ | ✅ |
| アルバム／アルバムアーティスト | ❌ | ✅ |
| ジャケット | ❌ | ✅ |
| 曲の長さ・再生位置 | ❌ | ✅ |

AmazonMusic SMTC Bridge は Amazon Music の横で動く小さな常駐アプリです。完全な曲情報を持った
メディアセッションを別に発行するので、Windows のメディアコントロール（SMTC）を読むアプリなら
どれでもその情報を使えます。

## 特徴

- **曲情報がそろう** — 曲名、アーティスト、アルバム、アルバムアーティスト、ジャケット、曲の長さ、再生位置
- **SMTC 対応アプリならどこでも** — Windows のメディア表示、ロック画面、FluentFlyout、Pano Scrobbler など
- **再生・一時停止ボタンが効く** — 操作は Amazon Music に伝わります
- **入れたら放っておける** — Windows と一緒に起動してタスクトレイに常駐し、Amazon Music が動いている間だけ表示されます
- **通知の片付け（任意）** — Amazon Music の「再生中」通知が通知センターに溜まり続けるのを防げます
- **日本語・英語対応** — Windows の表示言語に合わせます
- **無料・オープンソース** — MIT ライセンス。アカウント不要、テレメトリーなし（通信するのは Amazon のサーバーからのジャケット取得だけです）

## 動作環境

- Windows 10 バージョン 1809 以降、または Windows 11
- **Microsoft Store 版**の Amazon Music（単体の `.exe` 版はまだ動作確認していません）

## インストール

1. [**最新のリリース**](https://github.com/Fuku856/Amazon-Music-SMTC-Bridge/releases/latest)を開きます。
2. **`AmazonMusic-SMTC-Bridge_v<バージョン>_install.cmd`** をダウンロードします（必要なのはこのファイル 1 つだけです）。
3. ダブルクリックし、管理者の確認画面で「はい」を選びます（1 回だけ出ます）。

インストーラーがアプリのダウンロード、証明書の登録、インストール、起動まで行います。
タスクトレイに音符のアイコンが出れば完了です。更新するときも、新しいバージョンのインストーラーを同じように実行します。

初回起動時に、通知へのアクセスを許可するか Windows から聞かれることがあります。
**デバッグポートのみ**（[後述](#曲情報の取得方式の選び方)）で使う予定がなければ許可してください。

> [!NOTE]
> このアプリは有料の証明書ではなく自前の（自己署名の）証明書で署名しているため、
> インストーラーが先に証明書を登録する必要があります。管理者権限が要るのはこの部分です。

<details>
<summary><b>手動でインストールする場合</b></summary>

同じリリースから `.cer` と `.msix` をダウンロードします。以下のコマンドは v1.3.0 の例なので、
ファイル名はダウンロードしたバージョンに合わせて変えてください。

**管理者として実行した PowerShell** で証明書を登録します:

```powershell
Import-Certificate -FilePath .\AmazonMusic-SMTC-Bridge_v1.3.0.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
```

続いて**通常の（管理者ではない）PowerShell** でアプリをインストールします:

```powershell
Add-AppxPackage .\AmazonMusic-SMTC-Bridge_v1.3.0.msix
```

`.cer` をダブルクリックして証明書を入れるのは避けてください。ウィザードの既定では証明書が
違う場所に入り、インストールが `0x800B0109` で失敗します。ウィザードを使う場合は
**ローカル コンピューター** → **信頼されたユーザー** を選んでください。

</details>

## メディアアプリの設定

インストール後は Amazon Music のセッションが **2 つ** 並びます。Amazon Music 本体の（空の）セッションと、
このアプリの（情報がそろった）セッションです。メディアセッションを読むアプリでは、
**Amazon Music をオフにして、AmazonMusic SMTC Bridge をオンに**してください。

**Pano Scrobbler**

1. アプリ一覧で **Amazon Music を無効にします**。そのままだと同じ曲が 2 回スクロブルされます。
2. **AmazonMusic SMTC Bridge を有効にします**。初めて検出されたときは Pano Scrobbler から通知でも聞かれます。

**FluentFlyout**

**アプリのフィルタリング** を開き、ブロックリストに `AmazonMobileLLC` を追加します。
一覧から「Amazon Music」を選ぶとこのアプリまで隠れてしまうので、手で入力してください。

## 使い方

設定が済めば、あとは何もする必要はありません。Amazon Music を開いて再生すれば、自動的に曲情報が反映されます。

> [!IMPORTANT]
> 既定の設定では、Amazon Music を開いたときに曲情報を読み取るため **Amazon Music を 1 回再起動します**。
> 再生は曲の先頭からやり直しになります。これを避けたい場合は
> [曲情報の取得方式の選び方](#曲情報の取得方式の選び方) を参照してください。

## 設定

タスクトレイのアイコンを右クリックします:

| メニュー | 既定 | 内容 |
|---|---|---|
| ログを表示 | | 動作ログを開きます。不具合報告に使います。 |
| 曲情報の取得方式 | 自動 | 曲情報の読み取り方です。下記参照。 |
| デバッグポート付きで再起動 | | Amazon Music を今すぐ再起動して、読み取れる状態にします。 |
| 常にデバッグポート付きで動かす | ON | Amazon Music を開いたときに自動で再起動します。 |
| セッションの優先順位 | OFF | メディアキーやメディア表示の対象に、Windows が Amazon Music 本体の空のセッションを選ばないようにします。一瞬ちらつくことがあります。スクロブラーには不要です。 |
| Amazon Music の曲変更通知を通知センターから消す | OFF | Amazon Music の「再生中」通知を読み取った後に消します。既に溜まっている分も消します。 |
| 曲変更通知のバナーも出さない | ON | 上の設定と組み合わせて使います。Windows の設定で Amazon Music の通知バナーをオフにします。 |
| ジャケットをオフライン用に保存 | OFF | ジャケットを最大 100 件ディスクに保存し、オフラインでも表示できるようにします。 |
| 言語 | Windows の言語 | English または日本語。 |

このアプリは Windows と一緒に起動します。**設定 > アプリ > スタートアップ** からオフにできます。

### 曲情報の取得方式の選び方

| 取得方式 | 仕組み | 知っておきたいこと |
|---|---|---|
| **自動**（推奨） | 使えればデバッグポート、使えなければ通知 | 両方のいいとこ取り |
| **デバッグポートのみ** | Amazon Music の画面から曲情報を直接読み取る | 最も正確。Amazon Music を 1 回再起動します。 |
| **通知のみ** | Amazon Music の「再生中」通知を読み取る | Amazon Music を再起動しませんが、Amazon Music のウィンドウが前面にある間は曲が更新されません。Amazon Music の通知をオンにしておく必要があります。 |

> [!WARNING]
> **デバッグポートについて。** デバッグポートを使う方式では、Amazon Music が開発者用のポートを開いた状態で動きます。
> その間は、同じ PC 上のどのプログラムでも、ログイン済みの Amazon Music に接続して中でコードを実行できてしまいます。
> ポート番号をランダムにして狙われにくくしていますが、完全には防げません。
> これが許容できない場合は **通知のみ** を選んでください。

## トラブルシューティング

<details>
<summary><b>同じ曲が 2 回スクロブルされる／空の Amazon Music プレイヤーが表示される</b></summary>

そのアプリで Amazon Music 本体のセッションがオンのままになっています。
[メディアアプリの設定](#メディアアプリの設定) を参照してください。
</details>

<details>
<summary><b>Amazon Music を開くと一度閉じて開き直す</b></summary>

既定の設定ではこれが正常な動作です（デバッグポート付きで起動し直しています）。
**常にデバッグポート付きで動かす** をオフにするか、取得方式を **通知のみ** にしてください。
</details>

<details>
<summary><b>Amazon Music を前面にしていると曲が切り替わらない</b></summary>

通知方式で動いています（自分で選んだか、デバッグポートが使えなかったため）。Amazon Music は
ウィンドウにフォーカスがある間は通知を出しません。**自動** か **デバッグポートのみ** にするか、
トレイメニューの **デバッグポート付きで再起動** を実行してください。
</details>

<details>
<summary><b>FluentFlyout からこのアプリが消えた</b></summary>

FluentFlyout のブロックリストに「Amazon Music」が入っていると思われます。`AmazonMobileLLC` に書き換えて
FluentFlyout を再起動してください。このアプリが v1.1.0 以前の場合は、あわせて更新してください。
</details>

<details>
<summary><b>手動インストールが <code>0x800B0109</code> で失敗する</b></summary>

証明書が違う場所に入っています。`.cer` をダブルクリックせず、
[手動でインストールする場合](#インストール) の `Import-Certificate` コマンドで登録してください。
</details>

<details>
<summary><b>再生バーを動かしても何も起きない</b></summary>

シークには対応していません。再生位置の表示はできますが、シーク操作を Amazon Music に伝える方法がありません。
</details>

解決しない場合は [Issue を作成](https://github.com/Fuku856/Amazon-Music-SMTC-Bridge/issues)し、
**ログを表示** の内容を添付してください。

## 既知の制限

- メディア表示からのシークには対応していません。
- 動作確認は Microsoft Store 版の Amazon Music のみです。デバッグポートを使う方式は Store 版が必要です。
- Amazon Music の内部を読み取っているため、今後の Amazon Music の更新で動かなくなる可能性があります。その場合は別の方式に自動で切り替わります。
- 曲の切り替えが反映されるまで最大 2 秒かかります。

すべての制限事項と実機での検証状況は [仕組み](docs/TECHNICAL.ja.md) にまとめています。

## アンインストール

1. **Amazon Music の曲変更通知を通知センターから消す** をオンにしていた場合は、先に
   **曲変更通知のバナーも出さない** をオフにしてください。そのままだと、このアプリを消した後も
   Amazon Music の通知バナーがオフのまま残ります。
2. **設定 > アプリ > インストールされているアプリ** から **AmazonMusic SMTC Bridge** をアンインストールします。
3. 必要なら、**ローカル コンピューター > 信頼されたユーザー** から `AmazonMusicSmtc` の証明書を削除します
   （`certlm.msc` を実行）。

[メディアアプリの設定](#メディアアプリの設定) で変えた設定も元に戻してください。

## ソースからのビルド

.NET 10 SDK と開発者モードが必要です。

```powershell
.\tools\build-dev.ps1
```

パッケージの作成、リリース、署名については [開発者向け情報](docs/DEVELOPMENT.ja.md) を参照してください。

## コントリビュート

不具合報告やプルリクエストを歓迎します。不具合を報告するときは、Windows のバージョン、
Amazon Music のバージョン、使っている取得方式、**ログを表示** の内容を添えてください。

## ライセンス

[MIT](LICENSE)

このプロジェクトは Amazon とは関係がなく、Amazon による承認も受けていません。
Amazon Music は Amazon.com, Inc. またはその関連会社の商標です。
