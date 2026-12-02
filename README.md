# Sugarbell Studio

Unity 2022.3向けのエディター拡張です。Hierarchy・Project・Inspectorをパステルに着せ替え、素材の検索とお気に入りを使えます。

## スクリーンショット

**Unityエディター全体** — Sugar Pinkを適用したデモ画面。Hierarchy・Project・Inspectorの配色と枠線を確認できます。

![Sugar Pinkを適用したUnityエディター](docs/images/unity-sugar-pink.png)

<details>
<summary>外観設定の画面を見る</summary>

テーマ、背景色、枠線、書体、フォルダーのデザインを設定できます。以下はv0.5.1の画面です。

<img src="docs/images/sugarbell-appearance.png" alt="Sugarbell Studioの外観設定" width="432">

</details>

## 導入

Releasesから `SugarbellStudio_0.5.1.unitypackage` を取得し、Unityの **Assets → Import Package → Custom Package…** で読み込みます。**Tools → Sugarbell Studio → Open** で開きます。0.5.0からは上書きできます。

## 開発の記録

- **v0.1.0** 初期プロトタイプ。Unity 2022.3向けにHierarchyのピンク装飾、ハート、Projectの種類別マークを試作した。当時のパッケージ名はMochi Dressing。
- **v0.2.0** Sugarbell Studioとして再設計。日本語UI、名前やパスでの検索、お気に入り、種類別アイコンの設定を追加した。
- **v0.3.0** 小さな目印中心の見え方を見直し、パネルの色重ね、Sugar PinkとLilac Milk、設定画面のパステル配色を追加した。
- **v0.4.0** 背景を直接着色する方式を試し、4種類のテーマとフォルダー本体の着せ替えを追加した。一部の環境でHierarchyとProjectの内容が見えなくなる不具合が判明した。通常は修正版を利用してください。
- **v0.5.0** 標準パネルの描画処理を差し替える方式を廃止し、一覧の表示を復旧。Unityの背景スタイルを変更する方式で、上部バーやタブまで配色を広げ、書体を選べるようにした。別のUnity 2022.3.22f1プロジェクトで選択・フォルダー操作を確認した。
- **v0.5.1** 淡い配色でも境目が分かるよう、パネル・タブ・設定欄に枠線を追加。対応するツールバーやInspectorのラベルにも書体の適用範囲を広げた。Unity 2022.3.22f1で枠線とMeiryo UIを確認した。

当時のすべてのソース履歴を再現したものではありません。このリポジトリには最新版のソースと、保存していた各版の配布ファイルを掲載します。配布物に購入素材や作業用Unityプロジェクトは含めていません。掲載画像はデモ画面です。

## 次のバージョンを配布する

1. 完成した `distributions/SugarbellStudio_X.Y.Z.unitypackage` と公開文 `notes/vX.Y.Z.md` を、更新したソースと一緒にコミットします。
2. そのコミットの `vX.Y.Z` タグをGitHubに送ると、GitHub Actionsが対応するファイルを付けてリリースを作ります。ファイルと公開文が揃っていることが条件です。
3. 過去版をまとめて公開する場合も、Actionsが有効になった状態で各タグを送ります。過去版のタグは配布記録で、その時点のソースのスナップショットではありません。


