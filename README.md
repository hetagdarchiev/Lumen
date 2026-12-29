<p align="center">
  <b>English</b> · <a href="README.ru.md">Русский</a> · <a href="docs/QUICKSTART.md#es">Español</a> · <a href="docs/QUICKSTART.md#zh">简体中文</a> · <a href="docs/QUICKSTART.md#ja">日本語</a>
</p>

<h1 align="center"><img src="Lumen/Assets/mark.png" width="32" alt=""> Lumen</h1>

<p align="center">
  <b>Track expenses and see what your subscriptions cost each month and year.</b><br>
  Sync over Wi-Fi and choose which subscriptions your family can see.
</p>

<p align="center">
  <b><a href="https://github.com/hetagdarchiev/Lumen/releases/download/v1.3.0/Lumen-1.3.0-Android.apk">Android&nbsp;APK</a></b> ·
  <b><a href="https://github.com/hetagdarchiev/Lumen/releases/download/v1.3.0/Lumen-1.3.0-Windows-x64.exe">Windows&nbsp;x64</a></b> ·
  <b><a href="#downloads">macOS&nbsp;&amp;&nbsp;Linux</a></b> ·
  <a href="https://github.com/hetagdarchiev/Lumen/releases/latest">All&nbsp;downloads</a>
</p>

![Lumen showing income and expense trends on desktop and a list of upcoming subscription renewals on a phone. All figures are sample data.](Preview/en/overview.png)

Lumen is an offline personal finance app for Android, Windows, macOS and Linux. It saves your entries on your device. Try it with sample data. No account or bank connection is required.

## Downloads

| Platform | Lumen 1.3.0 | Getting started |
| --- | --- | --- |
| Android 6+ | [Signed APK](https://github.com/hetagdarchiev/Lumen/releases/download/v1.3.0/Lumen-1.3.0-Android.apk) | Open the APK on your phone. This build is distributed outside the Play Store. |
| Windows | [x64](https://github.com/hetagdarchiev/Lumen/releases/download/v1.3.0/Lumen-1.3.0-Windows-x64.exe) · [ARM64](https://github.com/hetagdarchiev/Lumen/releases/download/v1.3.0/Lumen-1.3.0-Windows-arm64.exe) | Run the EXE. Most PCs use x64. The .NET runtime is included. |
| macOS | [Apple silicon](https://github.com/hetagdarchiev/Lumen/releases/download/v1.3.0/Lumen-1.3.0-macOS-Apple-Silicon.zip) · [Intel](https://github.com/hetagdarchiev/Lumen/releases/download/v1.3.0/Lumen-1.3.0-macOS-Intel.zip) | Unzip and move `Lumen.app` to Applications. |
| Linux | [x64](https://github.com/hetagdarchiev/Lumen/releases/download/v1.3.0/Lumen-1.3.0-Linux-x64.tar.gz) · [ARM64](https://github.com/hetagdarchiev/Lumen/releases/download/v1.3.0/Lumen-1.3.0-Linux-arm64.tar.gz) | Extract and run `./Lumen/Lumen`. Requires glibc and X11 or XWayland. |
| iPhone & iPad | [Source project only](Lumen.iOS) | Requires a Mac, Xcode and Apple signing. [Build instructions in Russian](docs/BUILD.md#iphone). |

[Verify the SHA-256 checksums](https://github.com/hetagdarchiev/Lumen/releases/download/v1.3.0/SHA256SUMS.txt) · [Release notes](https://github.com/hetagdarchiev/Lumen/releases/tag/v1.3.0)

The Windows executable has no publisher signature. The macOS app has no Developer ID signature or Apple notarization. Your system may warn you or block launch. Before updating, save a backup and update all linked devices.

## Try it with one subscription

1. Open **Subscriptions** (**Subs** on a phone). Compare the monthly and yearly totals, then check which renewal is due next.
2. When you're ready to use your own data, choose **Settings → Remove examples**. On a phone, find Settings under **More**. Pick a currency in **My profile**.
3. Add a yearly plan that costs $120. Lumen counts it as $10 per month. Choose **Renew**, **Cancel** or **Decide** and set a reminder. On mobile, enable notifications in **Settings → Reminders**.
4. Pay or cancel with the provider. After paying, choose **Record renewal** to advance the date and optionally log the expense.

<p align="center">
  <img src="Preview/en/subscriptions.png" width="30%" alt="Subscription totals, billing periods and renewal decisions">
  <img src="Preview/en/analytics.png" width="30%" alt="Income and expenses over 12 months with a category breakdown">
  <img src="Preview/en/calendar.png" width="30%" alt="Calendar with transactions, tasks and subscription dates">
</p>

Log income and purchases, compare spending by category, and see bills alongside your [to-do list](Preview/en/tasks.png) in the calendar. Switch languages under **Settings → Appearance → App language**. Each device remembers its own choice.

## Share a plan with family

For example, share **Spotify Family** so another member can update its price or renewal date. Leave your individual music plan private. Your transactions, notes, tasks and reminders stay out of the family list. Another member’s plan never counts towards your spending.

1. Connect both phones to the same Wi-Fi. On one phone, open **Subs → Family → Create a family**. No computer is needed.
2. Select **Invite a member**, enter a name and tap **Get code**. Send the **F1** invitation privately to one person. Create a separate invitation for each device.
3. On the other phone, paste the full invitation under **Subs → Family** and tap **Connect**. On the owner's device, use **Choose subscriptions** to select what to share. Sample entries can't be shared.

[See the family list](Preview/family-en.png) · [Edit a shared renewal](Preview/edit-en.png)

The organizer, owner and editor need to be reachable on the same local network. On Android, select **Enable** in the Family screen and allow notifications to keep sharing with the screen locked. Reopen Lumen after a reboot or force stop. Battery restrictions can interrupt the connection. On other platforms, keep the app open.

> **Use only F1 invitations for family members.** The personal sync code gives access to your entire ledger.

## Sync your own phone and computer

On your computer, open **Settings → Sync → Create code on this PC**. Copy the full code to **More → Sync** on your phone and tap **Connect**. Try adding a task. With both apps open on the same home network, it should appear on the other device within seconds.

You can keep working offline. Changes merge when both apps reconnect on the local network. Sync also propagates deletions. Transfers use TLS. Lumen stores local data and JSON backups without app-level encryption. Keep a separate backup via **Settings → Save backup**.

## Feedback

If Lumen helped you catch a renewal, consider giving the project a **★ Star** at the top of this page.

[Report a bug](https://github.com/hetagdarchiev/Lumen/issues/new?template=bug.yml) · [Suggest a feature](https://github.com/hetagdarchiev/Lumen/issues/new?template=feature.yml)

Write in any language. Issues are public, so use made-up examples and keep backups, pairing codes and QR codes private.

## Run from source

The mobile and desktop apps share a C# and Avalonia codebase. Install .NET SDK 9.0.203 as specified in [global.json](global.json), then run the desktop app.

```sh
git clone https://github.com/hetagdarchiev/Lumen.git
cd Lumen
dotnet run --project Lumen.Desktop -c Release
```

[Build and test guide (RU)](docs/BUILD.md) · [CI checks](https://github.com/hetagdarchiev/Lumen/actions/workflows/checks.yml) · [Sync code](Lumen/Sync) · [Translations](Lumen/Localization) · [Third-party notices](THIRD-PARTY-NOTICES.txt)
