# Lumen

[English](../README.md) · [Русский](../README.ru.md) · [Español](#es) · [简体中文](#zh) · [日本語](#ja)

<a id="es"></a>

## Español · Primeros pasos

En [la última versión](https://github.com/hetagdarchiev/Lumen/releases/latest), abre **Assets**. Instala el APK en Android 6 o posterior, abre el EXE en Windows o descomprime el ZIP en macOS y mueve `Lumen.app` a Aplicaciones. En Linux, descomprime el archivo `.tar.gz` y ejecuta `./Lumen/Lumen`. Para iPhone y iPad solo hay un [proyecto de iOS](../Lumen.iOS). Necesitas un Mac con Xcode para [compilarlo y firmarlo](BUILD.md#iphone).

**¿Actualizas desde la versión 1.x?** Antes de instalar 2.0, crea una copia en cada dispositivo con **Ajustes → Crear copia**. Protege el archivo JSON, que se puede leer sin contraseña. Actualiza todos los dispositivos vinculados. En Android, instala el APK sin desinstalar Lumen. Al abrir la nueva versión, se cifra el diario local. La versión anterior ya no podrá leerlo.

**Linux** · Si tras actualizar no ves tus registros, conserva la carpeta anterior. [Cómo recuperar tus datos](LINUX.md) (en inglés).

### Empieza con tus datos

1. Abre **Ajustes** desde **Más** en el móvil o desde la barra lateral en el ordenador. En **Apariencia → Idioma de la aplicación**, elige **Español** en cada dispositivo.
2. El registro comienza vacío. Al actualizar, Lumen conserva tus cambios y elimina los ejemplos originales que reconoce. Elige la moneda en **Mi perfil → Moneda**. Se aplica a todos los registros sin convertir los importes.
3. En **Resumen → + → Suscripción**, indica el servicio, el importe y el vencimiento. Si eliges **Año** y pagas 120 € al año, verás un promedio de 10 € al mes. En el móvil, selecciona **Ajustes → Recordatorios → Activar avisos**. El pago o la cancelación se hacen en el propio servicio.
4. En **Plan**, añade carteras, límites, metas de ahorro y pagos periódicos. Pulsa **Hasta el cobro** para ver el cálculo por día. Con **Escanear recibo**, revisa el total y la fecha antes de guardar. La imagen se procesa en el dispositivo.

### Conecta tus dispositivos

Abre Lumen en la misma red local. Elige el código según lo que quieras compartir.

- **Tu móvil y tu ordenador.** En el ordenador, abre **Ajustes → Sincronización → Crear código en este PC**. En el móvil, abre **Más → Sincronización**, elige **Escanear código QR** o pega la línea completa. Revisa el código y pulsa **Conectar**. Mantén ambas aplicaciones abiertas. **No compartas este código.** Da acceso a todos tus registros y las eliminaciones también se sincronizan.
- **Familia por wifi, sin necesidad de ordenador.** En un móvil, abre **Suscr. → Familia → Crear familia**. Pulsa **Invitar a alguien**, escribe un nombre y pulsa **Obtener código**. Crea una invitación por dispositivo y elige **Solo lectura** (opción inicial) o **Puede editar**. En el otro móvil, pega la línea completa con `F1` en **Suscr. → Familia** y pulsa **Conectar**. En **Elegir suscripciones**, marca solo las que quieras compartir. Puedes repartir el importe, indicar quién pagó y registrar devoluciones. **Compras** y **Presupuesto** son comunes y no modifican tu diario personal. Los ejemplos, movimientos y tareas quedan fuera.

El organizador, el titular de la suscripción y quien la consulta deben estar conectados. En Android, la sincronización en segundo plano solo funciona para **Familia** y está desactivada por defecto. Pulsa **Activar** y permite las notificaciones. Tras reiniciar el móvil o forzar el cierre, vuelve a abrir Lumen. En iOS, mantén Lumen en primer plano.

**Desde redes distintas.** La opción **Por Internet** requiere un [servidor HTTPS propio](RELAY.md). El código personal **L2** incluye la clave de tu diario cifrado. Los dispositivos pueden conectarse en momentos distintos. Para la familia usa invitaciones **F2**. El organizador y el titular de cada suscripción compartida deben estar conectados.

**Privacidad.** En **Ajustes → Seguridad** establece un PIN de al menos seis cifras o una contraseña de diez caracteres como mínimo. En macOS y Linux, sin esta protección la clave se guarda junto a los datos. En móviles compatibles puedes activar la biometría. Guarda una copia cifrada `.lumen` con una contraseña independiente. Incluye tus registros y perfil personales. Los datos compartidos del hogar y las claves de conexión quedan fuera. No hay servicio de recuperación de contraseñas.

---

[English](../README.md) · [Русский](../README.ru.md) · [Español](#es) · [简体中文](#zh) · [日本語](#ja)

<a id="zh"></a>

## 简体中文 · 快速上手

打开[最新版本](https://github.com/hetagdarchiev/Lumen/releases/latest)的 **Assets** 下载对应文件。Android 6 及以上版本安装 APK，Windows 运行 EXE，macOS 解压 ZIP 后将 `Lumen.app` 拖到“应用程序”。Linux 解压 `.tar.gz` 后运行 `./Lumen/Lumen`。iPhone 和 iPad 仅提供 [iOS 项目源码](../Lumen.iOS)，需在 Mac 上使用 Xcode [构建并签名](BUILD.md#iphone)。

**从 1.x 升级前**，请先在每台设备上选择 **设置 → 保存备份**。旧版 JSON 备份无需密码即可读取，请妥善保管。更新所有已配对设备。Android 上请直接覆盖安装，不要卸载旧版。首次打开 2.0 时，本地账本会自动加密，此后旧版将无法打开它。

**Linux** · 如果升级后看不到原有记录，请保留原来的文件夹。参阅[恢复账本的步骤](LINUX.md)（英文）。

### 首次使用

1. 在手机上打开 **更多 → 设置**，在电脑上从侧边栏打开 **设置**。进入 **外观 → 应用语言**，选择 **简体中文**。每台设备需单独设置语言。
2. 新账本为空。升级时，Lumen 会保留你编辑过的记录，并移除可识别的未修改示例。在 **个人资料 → 货币** 中为所有记录选择一种货币，例如 USD。切换货币不会按汇率换算金额。
3. 在 **概览 → + → 订阅** 中填写服务名称、金额和到期日。例如，年费为 120 美元，计费周期选 **每年**，月均费用就是 10 美元。在手机上选择 **设置 → 提醒 → 开启通知**。付款或取消订阅需前往服务商的平台办理。
4. 在 **计划** 中添加钱包、分类限额、储蓄目标和定期收支。点 **距发薪日** 查看每日可用金额的计算过程。用 **识别小票** 读取照片后，请先核对金额和日期再保存。图像在设备上处理。

### 连接设备

在同一局域网内打开 Lumen。根据要共享的内容选择连接方式。

- **同步自己的手机和电脑。** 在电脑上选择 **设置 → 数据同步 → 在此电脑生成配对码**。在手机上打开 **更多 → 数据同步**，选择 **扫描二维码** 或粘贴完整的一行。核对后点 **连接**。同步时请保持两端的应用打开。**不要把个人配对码发给别人。** 它允许访问全部记录，删除操作也会同步。
- **通过 Wi-Fi 与家人共享订阅，无需电脑。** 在一部手机上选择 **订阅 → 家庭 → 创建家庭**。点 **邀请成员**，输入姓名，再点 **获取邀请码**。每台设备使用单独的邀请。默认权限是 **仅查看**，也可以选 **可编辑**。在另一部手机上打开 **订阅 → 家庭**，粘贴以 `F1` 开头的完整内容，点 **连接**。在 **选择订阅** 中只勾选愿意共享的订阅。可平摊费用、指定付款人并标记还款。家庭的 **购物** 清单和 **预算** 独立于个人账本。示例、收支记录和任务不会共享。

组织者、订阅所有者和查看订阅的成员需同时在线。Android 的后台同步仅适用于 **家庭**，默认关闭。点 **开启** 并允许发送通知。重启手机或强行停止应用后，请重新打开 Lumen。iOS 上请让 Lumen 保持在前台。

**跨网络同步。** 使用 **通过互联网** 需先[自行部署 HTTPS 服务器](RELAY.md)。个人同步码 **L2** 包含账本密钥，请勿泄露。服务器保存加密副本，设备可分别上线。家庭共享请用 **F2** 邀请码。组织者和相应订阅的所有者仍需在线。

**隐私与备份。** 在 **设置 → 安全** 中设置至少六位数字的 PIN 码或至少十个字符的密码。在 macOS 和 Linux 上，如果未设置口令，密钥与数据保存在一起。支持的手机可启用生物识别。请使用独立密码保存加密的 `.lumen` 备份。备份包含个人账本和个人资料，不含家庭共享数据或配对密钥。应用不提供密码找回服务。

---

[English](../README.md) · [Русский](../README.ru.md) · [Español](#es) · [简体中文](#zh) · [日本語](#ja)

<a id="ja"></a>

## 日本語 · はじめに

[最新版](https://github.com/hetagdarchiev/Lumen/releases/latest)の **Assets** から端末に合うファイルをダウンロードします。Android 6 以降では APK をインストールし、Windows では EXE を起動します。macOS では ZIP を展開して `Lumen.app` を「アプリケーション」に移動します。Linux では `.tar.gz` を展開して `./Lumen/Lumen` を実行します。iPhone・iPad 向けには [iOS プロジェクト](../Lumen.iOS)のみを公開しています。Mac と Xcode での[ビルドと署名](BUILD.md#iphone)が必要です。

**1.x から更新する前に**、すべての端末で **設定 → バックアップを保存** を選びます。旧版の JSON はパスワードなしで読めるため、安全な場所に保管してください。連携した端末をすべて更新します。Android では旧版を削除せずに上書きします。2.0 の初回起動時に端末の帳簿が暗号化され、旧版では開けなくなります。

**Linux** · 更新後に以前の記録が見つからない場合は、以前のフォルダを残してください。[データの復元手順](LINUX.md)（英語）をご覧ください。

### 最初の設定

1. スマートフォンでは **その他 → 設定**、PC ではサイドバーの **設定** を開きます。端末ごとに **外観 → アプリの言語** で **日本語** を選びます。
2. 新しい帳簿は空です。更新時に編集済みの記録は残り、元のままと確認できたサンプルだけが削除されます。**プロフィール → 通貨** で、すべての記録に使う通貨（例：USD）を選びます。通貨を変更しても金額は換算されません。
3. **ホーム → + → サブスク** でサービス名、金額、有効期限を入力します。たとえば年額 120 ドルで支払い周期を **毎年** にすると、月平均は 10 ドルです。スマートフォンでは **設定 → リマインダー → 通知をオンにする** で通知を受け取れます。支払いや解約は各サービスで行ってください。
4. **プラン** でウォレット、カテゴリごとの予算、貯蓄目標、定期的な収支を登録します。**給料日まで** をタップすると、1 日あたりの金額の内訳を確認できます。**レシートを読み取る** で写真を選び、金額と日付を確認してから保存します。画像は端末内で処理されます。

### 端末をつなぐ

同じネットワーク内で Lumen を開き、共有する内容に応じて接続方法を選びます。

- **自分のスマートフォンと PC を同期する場合**　PC で **設定 → 同期 → このPCでコードを作成** を選びます。スマートフォンの **その他 → 同期** で **QRコードをスキャン** を選ぶか、コードを含む行全体を貼り付けます。内容を確認して **接続** をタップします。同期中は両方の端末でアプリを開いておきます。**このコードは他の人に教えないでください。** すべての記録にアクセスでき、削除も同期されます。
- **家族と Wi-Fi でサブスクを共有する場合**　PC は不要です。スマートフォンで **サブスク → ファミリー → ファミリーを作成** を選びます。**メンバーを招待** で名前を入力し、権限を **閲覧のみ**（初期設定）または **編集可** に設定し、端末ごとに **コードを発行** をタップします。別の端末の **サブスク → ファミリー** に `F1` で始まる行全体を貼り付け、**接続** をタップします。**共有する項目を選択** で選んだサブスクだけが共有されます。支払った人を指定して代金を割り勘にし、精算状況を記録できます。家族の **買い物** リストと **予算** は個人の帳簿とは別です。サンプル、収支、タスクは共有されません。

管理者、サブスクを共有した人、閲覧する人が同時に接続している必要があります。Android のバックグラウンド同期は **ファミリー** 専用で、初期設定はオフです。**オンにする** をタップして通知を許可してください。端末の再起動後やアプリの強制停止後は Lumen を開き直します。iOS では同期中に Lumen を画面に表示しておいてください。

**別のネットワークからの同期**　**インターネット経由** を使うには、[自分で HTTPS サーバーを用意](RELAY.md)します。個人用の **L2** コードには帳簿の暗号鍵が含まれます。他人に渡さないでください。サーバーに暗号化されたコピーを保存するため、端末ごとに異なる時間に接続できます。家族には **F2** で招待を送ります。管理者とサブスクの所有者は接続を維持してください。

**プライバシーとバックアップ**　**設定 → セキュリティ** で 6 桁以上の PIN または 10 文字以上のパスワードを設定してください。macOS と Linux では、未設定の場合は鍵がデータと同じ場所に保存されます。対応するスマートフォンでは生体認証を使用できます。別のパスワードで暗号化した `.lumen` バックアップには個人の帳簿とプロフィールが含まれます。家族の共有データや接続用の鍵は含まれません。パスワードの再発行はできません。
