# TinyCalc を Microsoft Store で配布する手順

Store 版は Microsoft が無料で署名してくれるため、インストール時の
SmartScreen 警告が出ません。個人開発者の登録料も無料です（2025年〜）。
ここでは、提出までに必要な作業を順に書きます。

## アプリ側の準備（済み）

- 同じソースから zip 版と Store 版の両方が出ます。実行時にパッケージ
  環境かどうかを判定し（`app/Packaging.cs`）、スタートアップ登録だけ
  仕組みを切り替えます。
  - zip 版: 従来どおり HKCU の Run キー
  - Store 版: マニフェスト宣言の StartupTask（設定画面のチェックで
    有効/無効を切り替え、Windows 側で無効化されている場合はその旨を表示）
- `packaging/Package.appxmanifest` … MSIX の定義
- `packaging/Assets/` … Store 用ロゴ一式（アイコンから生成済み）
- `packaging/build-msix.bat` … .msix を作るバッチ

## あなたの作業

### 1. 開発者アカウント登録（無料）

1. https://storedeveloper.microsoft.com を開く（必ずここから始める。
   別の入口だと旧フローになって登録料が出ることがあります）
2. 「Individual developer (free)」を選んで Microsoft アカウントでサインイン
3. 本人確認（身分証の撮影＋自撮り）を行う
4. Partner Center に入れるようになる

### 2. アプリ名の予約

1. Partner Center →「アプリとゲーム」→「新しい製品」→「アプリ」
2. 名前「TinyCalc」を予約する
   - 既に使われていたら、その旨を教えてください。表示名を変えて
     対応します（例: TinyCalc – 1行電卓＆ランチャー）

### 3. Identity の差し替え

Partner Center の製品ページ →「製品 ID」にある
「パッケージ/ID/名前」と「パッケージ/ID/発行者」を、
`packaging/Package.appxmanifest` の `<Identity>` の
PLACEHOLDER 部分へ貼り替える。
（この2つの値を教えてもらえれば、こちらで差し替えて push します）

### 4. .msix を作る

Windows PC で `packaging\build-msix.bat` を実行する。
前提: .NET 8 SDK と Windows SDK（makeappx）が入っていること。
`packaging\Output\TinyCalc-<版>.msix` ができる。

※ ローカルでインストールして試すには署名証明書が別途必要です。
Store 提出だけなら署名は不要（Microsoft が署名します）。

### 5. 提出

Partner Center の製品ページから:

1. パッケージ: 作った .msix をアップロード
2. ストアの掲載情報: 説明文・スクリーンショット（紹介記事の文面と
   スクリーンショットが使えます）
3. 年齢レーティング: 質問票に回答（暴力・課金など無し）
4. プライバシー: TinyCalc は通信しないので「個人データを収集しない」
   旨を申告（プライバシーポリシーの URL を求められたら、wellvil.com
   に簡単なページを作って対応します）
5. 価格: 無料
6. 提出 → 審査（数日かかることがあります）

## Store 版と zip 版の違い（利用者向けの注意）

- 設定ファイルの場所が変わるため、zip 版の設定・ヒストリーは
  Store 版に引き継がれません（Store 版は初期状態から始まります）
- アップデートは Store が自動で行います
- スタートアップの有効/無効は、タスク マネージャーの
  「スタートアップ アプリ」でも管理されます
