# TinyCalc インストーラーの作り方 (Inno Setup)

難しくありません。スクリプト (`TinyCalc.iss`) は用意済みなので、
Windows PC で Inno Setup を使ってコンパイルするだけです。
※ この Linux 環境では Inno Setup を実行できないため、ビルドは Windows 側で行います。

## 手順
1. Windows PC に Inno Setup 6 を入れる (無料、https://jrsoftware.org/isdl.php)
   - 日本語ランゲージファイル同梱のものを選ぶ
2. このリポジトリ一式 (tiny-calc フォルダー) を Windows PC にコピーする
   - `publish` フォルダー (配布用ビルド一式) が入っていることを確認
3. `installer\TinyCalc.iss` を Inno Setup で開いて Compile (Ctrl+F9)
4. `installer\Output\TinyCalcSetup-0.0.11.exe` が完成

コマンドライン派なら:
```
"C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\TinyCalc.iss
```

## インストーラーがやること
- `%ProgramFiles%\TinyCalc` へ配置 (管理者権限不要: PrivilegesRequired=lowest なので実際はユーザー領域)
- スタートメニューにショートカット (デスクトップは任意タスク)
- アンインストール時に:
  - スタートアップ登録 (HKCU Run の TinyCalc) を削除
  - 設定・ヒストリー (%APPDATA%\TinyCalc) を消すかどうか確認ダイアログを出す
- インストール直後に起動するチェックボックス付き

## 注意
- インストーラーの exe 自体も未署名なので、SmartScreen の警告は当面出ます
  (回避策は署名証明書か Microsoft Store 配布。README.txt にも案内済み)
- バージョンを上げたら iss 内の MyAppVersion と AppId の扱いに注意
  (AppId は変えないこと。上書きインストールが効かなくなります)
