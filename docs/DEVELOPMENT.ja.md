# 開発者向け情報

[English](DEVELOPMENT.md) | [日本語](DEVELOPMENT.ja.md)

## ソースからのビルド

必要: .NET 10 SDK、開発者モード ON

```powershell
.\tools\build-dev.ps1
```

署名なしでパッケージ ID を得られる `Add-AppxPackage -Register` を使うため、開発中の反復では
証明書は不要です（`userNotificationListener` capability はパッケージ ID が無いと宣言できないため、
未パッケージの exe では成立しません）。

配布用の署名済みパッケージ:

```powershell
.\tools\pack-release.ps1 -Version 1.0.0 -OutputName AmazonMusic-SMTC-Bridge_v1.0.0
```

## リリース（GitHub Actions）

GitHub の **Actions > Release > Run workflow** から手動で実行します。バージョンの指定方法は2通り:

- **新規タグを作成**: ブランチを選び、「Version」に `v1.0.0` と入力（`v` を省いて `1.0.0` と入力しても同じで、
  タグは必ず `v1.0.0` になります）
- **既存タグを選択**: 「Use workflow from」で既存タグを選び、「Version」は空のまま

コマンドラインからも実行できます（ワークフロー名ではなくファイル名で指定します）:

```powershell
gh workflow run release.yml -f version=1.0.0
```

ワークフローがビルド・署名・パッケージングを行い、`AmazonMusic-SMTC-Bridge_v1.0.0.msix`、
`AmazonMusic-SMTC-Bridge_v1.0.0.cer`、`AmazonMusic-SMTC-Bridge_v1.0.0_install.cmd` を
Release に添付します。

### プレリリース（beta）

`v1.2.0-beta1` のようにプレリリース識別子を付けられます。この形式で指定したものは
「Publish as a pre-release」チェックの有無にかかわらず、必ずプレリリースとして公開されます。

MSIX の `Identity/Version` は **4部構成の数値のみ**で、`-beta1` のような文字列を持てません。
そのため識別子は**まるごとリビジョン 1 個に畳まれます**。使える識別子は
**`alpha` / `beta` / `rc` に 1〜9999 の番号を付けたもの**に限られます
（`-beta` のように番号が無いもの、`-rc.1` のように区切りが入るもの、
`-preview1` のような未定義の識別子はエラーになります）。

リビジョンは **系列ごとに 1 万番台を割り当て、そこに番号を足したもの**です
（`alpha` → 1万台、`beta` → 2万台、`rc` → 3万台）。番号だけを使うと
`-alpha1` と `-beta1` が同じパッケージ版数になり、片方を入れた環境にもう片方を
インストールすると `0x80073CFB`（同一バージョンは置換不可）で失敗します。
このエラーは `install.cmd` でも回復できず、アンインストール（＝設定とキャッシュの消失）が
必要になるため、系列まで含めて版数に反映しています。

| 入力 | タグ・資産名 | パッケージ版数 |
|---|---|---|
| `v1.2.0-alpha1` | `v1.2.0-alpha1` | `1.2.0.10001` |
| `v1.2.0-beta1` | `v1.2.0-beta1` | `1.2.0.20001` |
| `v1.2.0-beta2` | `v1.2.0-beta2` | `1.2.0.20002` |
| `v1.2.0-rc1` | `v1.2.0-rc1` | `1.2.0.30001` |
| `v1.2.0` | `v1.2.0` | `1.2.0.0` |

> **beta から最終版へ更新する場合**
> 最終版のリビジョンは `0` なので、beta より数値としては小さくなります。
> `install.cmd` は `-ForceUpdateFromAnyVersion` で自動的に再試行するため
> そのまま更新できますが、**手動で `Add-AppxPackage` する場合は同スイッチが必要**です。
>
> ```powershell
> Add-AppxPackage .\AmazonMusic-SMTC-Bridge_v1.2.0.msix -ForceUpdateFromAnyVersion
> ```

インストーラーは `pkg\install.cmd` を雛形として、そのリリースのパッケージのダウンロード URL・
ファイル名・署名証明書の thumbprint を埋め込んだものです。埋め込まれた thumbprint と一致しない
`.msix` はインストールを中止します。**リリースごとに専用のファイル**になるため、ファイル名にも
バージョンを含めています（生成は `pack-release.ps1` が自動で行います）。

署名には以下の Secrets に登録された固定の証明書（`CN=AmazonMusicSmtc`、有効期限 2036-08-01）を使います:

- `SIGNING_PFX_BASE64` — `.pfx` を Base64 にしたもの
- `SIGNING_PFX_PASSWORD` — その `.pfx` のパスワード

これらが未設定だと実行のたびに新しい自己署名証明書が作られ、ユーザーは更新のたびに別の証明書を
信頼し直すことになります。証明書を差し替える場合は両方をまとめて更新してください:

```powershell
$pw  = '<新しいパスワード>'
$pfx = "$env:TEMP\signing.pfx"
Export-PfxCertificate -Cert Cert:\CurrentUser\My\<thumbprint> -FilePath $pfx `
  -Password (ConvertTo-SecureString $pw -Force -AsPlainText)
gh secret set SIGNING_PFX_BASE64   --body ([Convert]::ToBase64String([IO.File]::ReadAllBytes($pfx)))
gh secret set SIGNING_PFX_PASSWORD --body $pw
Remove-Item $pfx
```

SMTC の中身を確認する検証スクリプト:

```powershell
.\tools\dump-smtc.ps1
```
