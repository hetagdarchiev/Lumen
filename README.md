<p align="center">
  <b>English</b> · <a href="README.ru.md">Русский</a> · <a href="docs/QUICKSTART.md#es">Español</a> · <a href="docs/QUICKSTART.md#zh">简体中文</a> · <a href="docs/QUICKSTART.md#ja">日本語</a>
</p>

<h1 align="center"><img src="Lumen/Assets/mark.png" width="32" alt=""> Lumen</h1>

<p align="center">
  <b>See what you can spend until payday and which subscriptions renew next.</b><br>
  Track money offline. Share a family budget and keep your own spending private.
</p>

<p align="center">
  <b><a href="https://github.com/hetagdarchiev/Lumen/releases/download/v2.1.0/Lumen-2.1.0-Android.apk">Android&nbsp;APK</a></b> ·
  <b><a href="https://github.com/hetagdarchiev/Lumen/releases/download/v2.1.0/Lumen-2.1.0-Windows-x64.exe">Windows&nbsp;x64</a></b> ·
  <b><a href="#downloads">macOS&nbsp;&amp;&nbsp;Linux</a></b> ·
  <a href="https://github.com/hetagdarchiev/Lumen/releases/tag/v2.1.0">All&nbsp;downloads</a>
</p>

<p align="center">
  <img src="Preview/v2/en/overview.png" width="73%" alt="Lumen desktop with the spendable daily balance, bills, income, expenses and tasks">
  <img src="Preview/v2/en/bills.png" width="22%" alt="Phone showing monthly and annual subscription costs and the next renewal">
</p>

Lumen is a personal finance app for phones and computers. New journals start empty. No account or browser required. The interface is available in English, Russian, Spanish, Simplified Chinese and Japanese.

<a id="downloads"></a>

## Download Lumen 2.1.0

[Code signing policy](docs/SIGNPATH.md) · [Privacy policy](docs/PRIVACY.md) · [Uninstall](docs/UNINSTALL.md) · [Support](https://github.com/hetagdarchiev/Lumen/issues)

The Windows EXEs in this release are **unsigned**. We are preparing an application to SignPath Foundation for future releases. The [Microsoft Store package](docs/store/README.md) is a preview for validation. No Store listing is live yet.

**New in 2.1** · Scan a code with the phone camera and confirm the destination. A fresh journal starts empty. Before updating, back up each device and upgrade all linked devices. Lumen keeps edited records and removes recognized, unchanged examples. [Security and firewall notices](docs/SECURITY.md).

> **Updating from 1.x?** In the old version, choose **Settings → Save backup** on each device. Store the unencrypted JSON privately. Update all linked devices. On first launch, 2.0 encrypts your local journal. Older versions cannot open the new format.

| Platform | Download | Installation |
| --- | --- | --- |
| Android 6+ | [Signed APK](https://github.com/hetagdarchiev/Lumen/releases/download/v2.1.0/Lumen-2.1.0-Android.apk) | Open the APK in Files. To update, install over the existing app. |
| Windows 10 (2004)+ | [x64](https://github.com/hetagdarchiev/Lumen/releases/download/v2.1.0/Lumen-2.1.0-Windows-x64.exe) · [ARM64](https://github.com/hetagdarchiev/Lumen/releases/download/v2.1.0/Lumen-2.1.0-Windows-arm64.exe) | Run the EXE. Most Intel and AMD PCs use x64. |
| macOS | [Apple Silicon](https://github.com/hetagdarchiev/Lumen/releases/download/v2.1.0/Lumen-2.1.0-macOS-Apple-Silicon.zip) · [Intel](https://github.com/hetagdarchiev/Lumen/releases/download/v2.1.0/Lumen-2.1.0-macOS-Intel.zip) | Unzip and move `Lumen.app` to Applications. |
| Linux | [x64](https://github.com/hetagdarchiev/Lumen/releases/download/v2.1.0/Lumen-2.1.0-Linux-x64.tar.gz) · [ARM64](https://github.com/hetagdarchiev/Lumen/releases/download/v2.1.0/Lumen-2.1.0-Linux-arm64.tar.gz) | Extract and run `./Lumen/Lumen`. Requires glibc and X11 or XWayland. [Upgrading on Linux](docs/LINUX.md). |
| iPhone & iPad | [Source + widget](Lumen.iOS) | Requires [Xcode and Apple signing](docs/BUILD.md#iphone). No signed IPA is available. |

[SHA-256 checksums](https://github.com/hetagdarchiev/Lumen/releases/download/v2.1.0/SHA256SUMS.txt) · [How to check a file](docs/TESTING.md#verify-download) · [Release notes](https://github.com/hetagdarchiev/Lumen/releases/tag/v2.1.0) · [Verification report](docs/TESTING.md)

Desktop downloads include .NET. Windows has no Authenticode publisher signature. The macOS app has no Developer ID signature or Apple notarization. Your system may warn you or block launch.

## Start with one payday and one bill

1. **Open Settings.** On a phone, find it under **More**. Set your currency and payday in **My profile**. Changing the currency does not convert amounts.
2. **Open [Plan](Preview/v2/en/plan.png).** Give each [wallet](Preview/v2/en/wallets.png) an opening balance, set a category budget and add recurring income or expenses. Transfers between your own wallets don't count as spending. Tap [Until payday](Preview/v2/en/payday.png) to see how bills, debts and savings goals affect your daily estimate.
3. **Tap + → Scan receipt.** Choose a photo and check the merchant, total, date, category and wallet before saving. Text recognition runs on the device. Windows needs an OCR language pack or Tesseract. On Linux and macOS install Tesseract with the receipt language. You can also paste text.
4. **Open [Subscriptions](Preview/v2/en/subscriptions.png).** A $120 yearly plan adds $10 to your monthly average. Choose **Renew**, **Cancel** or **Decide**. On a phone, enable **Settings → Reminders → Turn notifications on**. Manage actual payments and cancellations with the provider. After paying, choose **Record renewal** to move the date forward and optionally add an expense.

Explore [spending by category](Preview/v2/en/insights.png) or open the [calendar](Preview/v2/en/calendar.png) to see transactions, bills and [tasks](Preview/v2/en/tasks.png) together. In **Appearance**, reorder or hide [home cards](Preview/v2/en/home.png), choose a wallpaper, change the accent or switch to AMOLED.

## Share a plan with family

Share **Spotify Family** and keep your individual music plan private. Split the exact charge, select who paid and track repayments. The family has a separate shopping list and monthly budget. Personal transactions, notes and tasks stay out of the family view.

<p align="center">
  <img src="Preview/v2/en/split.png" width="30%" alt="Payer and individual shares including rounding">
  <img src="Preview/v2/en/shopping.png" width="30%" alt="Shared shopping list with a completed item">
  <img src="Preview/v2/en/budget.png" width="30%" alt="Monthly family budget with spending and remaining balance">
</p>

1. On the first phone, open **Subs → Family → Create a family → Invite a member**. Choose **View only** (default) or **Can edit**. Create a separate **F1** invitation for each device.
2. On the other phone, open **Subs → Family**. Scan the QR code or paste the entire invitation. Review it and tap **Connect**. Both phones should be on the same Wi-Fi network. No PC is needed.
3. On the owner's device, tap **Choose subscriptions**. Select only the plans you want to share. In [Family](Preview/v2/en/family.png), the organizer can change permissions, review activity and revoke access.

The organizer needs to be reachable. For a shared subscription its owner also needs to be online. On Android, enable background sharing in **Family** and allow notifications to stay connected with the screen locked. Reopen after reboot or force stop. Battery restrictions may interrupt sharing. On iPhone, keep the app open during sync.

## Sync your own devices

**Personal pairing gives access to your entire journal.** Only give family members an F1 or F2 invitation. Keep all codes and QR screenshots private.

| Connection | Setup | Availability |
| --- | --- | --- |
| Computer ↔ phone on your home network | On the computer, open **Settings → Sync → Create code on this PC**. On the phone, use **More → Sync → Scan QR code** or enter the full code. Check the destination and scope, then tap **Connect**. | Keep both apps open. Edits made offline merge on reconnect. |
| Personal devices on different networks | Use **Settings → Over the internet** and an **L2** code on your own [HTTPS relay](docs/RELAY.md). | The relay keeps an encrypted copy. Devices can connect at different times. |
| Family on different networks | Choose **Over the internet** in the family invitation to get an **F2** code. | The same live sharing rules apply. The relay forwards messages without keeping a family journal. |

Internet sync is optional. No server is configured by default. Local connections use TLS. Deletions sync too. When two devices edit the same record, the later edit wins. Deletion takes priority over a late edit.

## Lock and back up your journal

- In **Settings → Security**, set a PIN of at least six digits or a password of at least ten characters. Enable biometric unlock on supported phones. There is no password reset service.
- Lumen encrypts local records. Windows, Android and iOS use system key protection. **On macOS and Linux, without an app passcode the key is stored beside the data.**
- Use **Settings → Save backup** for an encrypted `.lumen` file with its own password. Keep the password separately. Import merges your personal journal and profile. Family boards, pairing credentials and local settings are excluded. Plain JSON exports and calendar files are readable without a password.
- On desktop, press **Ctrl+N** for an expense, **Ctrl+T** for a task or **Ctrl+L** to lock a protected journal. Use **⌘** on Mac. Windows offers tray and startup options. Phone widgets and shortcuts open quick actions after unlocking.

## Feedback and development

If Lumen helped you catch a renewal or share a bill, consider giving it a **★ Star** on GitHub.

[Report a bug](https://github.com/hetagdarchiev/Lumen/issues/new?template=bug.yml) · [Request a feature](https://github.com/hetagdarchiev/Lumen/issues/new?template=feature.yml)

Write in any language. Issues are public. Use made-up examples and keep receipts, backups, server credentials and pairing codes private.

The native apps share a C# and Avalonia codebase. Install .NET SDK 10.0.405 as pinned in [global.json](global.json), then run the desktop app.

```sh
git clone https://github.com/hetagdarchiev/Lumen.git
cd Lumen
dotnet run --project Lumen.Desktop -c Release
```

[Build and test (RU)](docs/BUILD.md) · [CI checks](https://github.com/hetagdarchiev/Lumen/actions/workflows/checks.yml) · [LAN sync](Lumen/Sync) · [Optional relay](Lumen.Relay) · [Translations](Lumen/Localization) · [Third-party notices](THIRD-PARTY-NOTICES.txt)

## License

Lumen's original code is available under the [MIT License](LICENSE). Libraries, fonts and other third-party materials retain their [own licenses](THIRD-PARTY-NOTICES.txt).
