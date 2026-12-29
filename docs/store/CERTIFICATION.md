# Microsoft Store submission for Lumen

Use this worksheet for the Windows MSIX edition. It contains suggested answers for the publisher to check against the build uploaded to Partner Center. Copy the text inside a block only into its matching field.

## Questions to resolve before submitting

1. **Publisher account.** Section 10.8.3 limits individual accounts when the core experience requires financial information. Lumen uses manually entered amounts for budgeting and does not ask for bank account credentials. Microsoft’s examples are open-ended, so confirm whether an individual account can submit this product. If a company account is required, use a verified account for the actual publisher. Confirm this before reserving a package identity. [Microsoft Store Policies](https://learn.microsoft.com/en-us/windows/apps/publish/store-policies)
2. **Private sharing.** Section 11.12 defines user-generated content broadly. Invited devices can read text written by other users. Confirm the scope of the rule for private, encrypted sharing. If it applies, address the in-app guidelines, reporting, review, removal and safety requirements before submitting. [Family sharing guidelines](FAMILY.md) and access controls alone do not establish compliance. [Microsoft Store Policies](https://learn.microsoft.com/en-us/windows/apps/publish/store-policies)

### Message for Partner Center support

Use **Help → Contact Support** in [Partner Center](https://learn.microsoft.com/en-us/windows/apps/publish/get-started). Send the questions as the publisher and keep the response with the submission records.

```text
Subject — Account eligibility and private household sharing in a budgeting app

We are preparing an MSIX submission for Lumen, a Windows desktop app. Personal budgeting works locally without an account. Users type income, expenses and subscription amounts or import their own records. Receipt recognition runs on the PC. Lumen does not require banking credentials, card numbers, tax IDs or access to an external financial account, and cannot move funds. Users explicitly consent before opening the journal.

Under policy 10.8.3, can an individual developer publish this app, or do the manually entered amounts used for budgeting require a company account?

Users can optionally invite specific devices to a private household. Participants can enter subscription names, shopping items and budget entries. There is no public feed or discovery directory. Connections run directly or through a user-configured relay with encrypted payloads. Organizers can revoke access, members can leave, and the developer cannot inspect or remotely delete their records.

Does section 11.12 apply to this form of private sharing? If so, which reporting, content removal and safety controls would Microsoft require given this architecture?
```

## Properties and availability

| Partner Center field | Suggested entry or check |
| --- | --- |
| Product | App for Windows PC, MSIX, x64 and ARM64. Match the minimum Windows version in the final manifest. |
| Product name | `Lumen` is a working title. Check availability and rights, then use the exact reserved title consistently in the listings and package. Copy the assigned package identity and publisher values from Partner Center. |
| Primary category | Personal finance → Budgeting + taxes. Leave the optional secondary category blank. |
| Price and purchases | Free, no trial, no paid add-ons, ads or in-app purchases. The publisher must confirm the price. Users track bills owed to other providers. |
| Access | No Lumen registration or test account. The first launch requires consent for the local journal. Pairing is optional and user-initiated. |
| Personal information | Yes. Lumen handles financial records, profile details and user-selected files. The app can share data between linked devices. Check the first-run consent, withdrawal and sharing screens in every language. |
| Privacy policy | [English](https://github.com/hetagdarchiev/Lumen/blob/main/docs/PRIVACY.md) · [Russian](https://github.com/hetagdarchiev/Lumen/blob/main/docs/PRIVACY.ru.md). Verify access without signing in. |
| Support contact | https://github.com/hetagdarchiev/Lumen/issues for general support. Public reports must exclude sensitive data. |
| Publisher details | Enter legal identity, address and regulatory contacts in Partner Center where required. Keep private details out of Git. |
| Markets | Select the markets the publisher can support after reviewing current eligibility, consumer protections, privacy, encryption export obligations and IARC availability. Check any default selection covering all markets. A translated listing alone does not establish market eligibility. |
| Release | Choose manual publication to inspect the result after certification, then publish when ready. |

See the Microsoft guidance on [categories](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/categories-and-subcategories), [privacy and support](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/support-info), [prices and markets](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/price-and-availability), [encryption export review](https://learn.microsoft.com/en-us/windows/apps/develop/security/export-restrictions-cryptography) and [publication timing](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/manage-submission-options).

## Localized listing fields

[English](listings/en-US.md) · [Русский](listings/ru-RU.md) · [Español](listings/es-ES.md) · [简体中文](listings/zh-CN.md) · [日本語](listings/ja-JP.md)

Use one listing per language. Choose the reserved product name in the dropdown. Copy the descriptions as plain text and enter each feature and keyword on its own. Leave **What’s new in this version** empty for the first submission. The drafts keep the short description under 270 characters and the full description under 10,000. Each lists eight features below 200 characters each and seven keywords below 40 characters each and 21 words in total. Check the exact fields if you change the reserved name. [Listing fields](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/add-and-edit-store-listing-info) · [Keywords and licensing](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/add-additional-information)

Confirm the distribution terms for the Windows package. Partner Center uses its standard application terms if the additional terms field is left empty. If the publisher elects to supply separate terms, use the approved text or a public URL for the applicable terms. Review the [source license](../../LICENSE) and [component notices](../../THIRD-PARTY-NOTICES.txt) with the actual packaged contents.

## Age ratings

Complete the [IARC questionnaire](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/age-ratings) for the actual product and metadata. Use the closest available non-game utility category. Let the questionnaire determine the rating.

- The shipped experience has no gambling, unrestricted web browser, ads, purchases, explicit content or location sharing.
- Disclose private user interaction where asked. Household members can see user-entered text and amounts, with editing restricted by membership and role. There is no public chat, open directory or matching with strangers.
- Distinguish built-in content from material entered by participants. Review any questions about user content and controls against the live wording and the answer from Microsoft.

## Restricted capability justification

For `runFullTrust`, verify the final manifest against [MSIX desktop packaging](https://learn.microsoft.com/en-us/windows/msix/desktop/desktop-to-uwp-manual-conversion) and [capability declarations](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/app-capability-declarations).

```text
Lumen is a packaged .NET and Avalonia Win32 desktop application. It needs runFullTrust to launch the desktop executable in the signed-in user's session. It uses native Windows APIs for the desktop window and tray, protects the local key with Windows DPAPI, opens user-selected files and uses sockets for optional device sync. It runs with the current user's permissions without administrator elevation. It installs no service or driver. Microsoft Store handles updates.
```

## Notes for certification

```text
No Lumen account, subscription or test credentials are required. Use fictional data. The Store edition has a separate local journal from the standalone Windows edition.

1. Choose English at first launch. Review the privacy policy. Exit leaves the journal closed. Relaunch and select I agree to data processing and storage to test the journal. Sync starts off.
2. On Overview, select + and add a subscription called Test plan. Set the amount to 120, select Year and choose a future date. In Subscriptions, verify the monthly average of 10 and annual cost of 120. Payments and cancellations happen with the service provider.
3. Press Ctrl+N to add an expense of 5. Press Ctrl+T to add a task. Check Calendar and Overview, then close and reopen Lumen to confirm that the records persist.
4. Optional local sync uses two test devices running Lumen on a trusted network. On one PC open Settings > Sync > Create code on this PC. Enter the complete code on the second device under Sync and connect. Both devices exchange the full journal. Keep pairing codes private.
5. For separate family sharing, use two test profiles without personal pairing. Add Test plan on one PC. Open Settings > Family > Create a family > Invite a member and generate a local invitation. Enter it under Family on the other device. Use Choose subscriptions on the owner device to share Test plan. Personal expenses stay out of Family. Use Revoke access to end the invitation.
6. Internet sync needs a user-configured HTTPS relay. No developer service is configured. Optional receipt recognition uses a Windows OCR language pack or a locally installed Tesseract. Manual entry works offline.
7. Open Settings > App and updates > Withdraw consent and exit. The journal stays on the PC and requires consent again. Resetting the test package in Windows clears its local data.
```
