# Code signing policy

**Status · Prepared for application.** The portable Windows executables in [Lumen 2.1.0](https://github.com/hetagdarchiev/Lumen/releases/tag/v2.1.0) are unsigned. This project has no confirmed SignPath Foundation approval. The following policy covers future portable Windows builds on x64 and ARM64. Microsoft Store distribution, Android and Apple signing have separate processes.

**Attribution for approved, signed releases only**

> Free code signing provided by [SignPath.io](https://about.signpath.io/), certificate by [SignPath Foundation](https://signpath.org/)

### Proposed responsibilities

| Role | Proposed member | Responsibility |
| --- | --- | --- |
| Author and committer | [@hetagdarchiev](https://github.com/hetagdarchiev) | Maintain source, dependencies, packaging and build workflows. |
| Reviewer | [@hetagdarchiev](https://github.com/hetagdarchiev) | Review outside contributions, especially changes to the build and dependencies, before merging them. |
| Release approver | [@hetagdarchiev](https://github.com/hetagdarchiev) | Review the release diff, commit, test results, artifacts and origin evidence. Approve each signing request manually in SignPath. |

The repository owner must confirm these roles before applying. Record any additional maintainers here when they join. Everyone with source or signing access must use multi-factor authentication on GitHub and SignPath. An automated submitter may request a signature. Only a designated human approver may authorize one.

[Privacy policy](PRIVACY.md) · [На русском](PRIVACY.ru.md) · [Uninstall](UNINSTALL.md) · [Security notices](SECURITY.md)

Only the two project executables built from the reviewed commit on GitHub-hosted runners may be submitted. Third-party binaries never receive the project's signature individually. The signing configuration restricts filenames and Windows metadata. Every signed executable must pass Authenticode verification against the expected certificate and carry a timestamp.

### Before applying

1. Confirm the [MIT license](../LICENSE), copyright ownership and [third-party notices](../THIRD-PARTY-NOTICES.txt). Check the actual Windows distribution for proprietary components, assets, license restrictions and any applicable system library exceptions. Resolve uncertainties with the Foundation before requesting a signature.
2. Review the [Foundation conditions](https://signpath.org/terms) for licensing, network disclosures, system changes, uninstallation and contributor access. Confirm the team and MFA. Verify that downloads link to this page with the text **Code signing policy**.
3. Run [Windows EXE · SignPath](https://github.com/hetagdarchiev/Lumen/actions/workflows/signpath.yml) from `main` with **sign unchecked**. This mode needs no SignPath account, token or environment. The [workflow](../.github/workflows/signpath.yml) runs journal and QR checks, publishes two self-contained builds and verifies the unsigned files. Keep the successful run URL and exact commit for review. GitHub retains the unsigned test artifact for seven days.
4. Use the [application form](https://signpath.org/apply). Include the [repository](https://github.com/hetagdarchiev/Lumen), [public downloads](https://github.com/hetagdarchiev/Lumen/releases), policy, workflow run and verifiable evidence of active use. The Foundation assesses project reputation and eligibility. Use actual project statistics and disclose any unresolved detection reported against a release binary.

### After Foundation approval

1. In SignPath, configure the [GitHub trusted build system](https://docs.signpath.io/trusted-build-systems/github) for the approved project. Connect the [SignPath GitHub App](https://github.com/apps/signpath) to this repository as instructed by the Foundation. Restrict signing to this repository, the release workflow and the protected `main` branch. Require verified origin, GitHub-hosted runners, human approval and timestamping. Grant the CI account only submitter access for the intended signing policy.
2. Import [artifact-configuration.xml](../scripts/signpath/artifact-configuration.xml) as the ZIP configuration and validate it in SignPath. GitHub uploads one ZIP containing two EXEs at its root. The workflow supplies a required `version` from the [desktop project](../Lumen.Desktop/Lumen.Desktop.csproj). For version `2.1.0`, the product name is `Люмен`, product version is `2.1.0`, file version is `2.1.0.0` and the .NET app host records `Lumen.Desktop.dll` as the original filename. See the [metadata examples](https://docs.signpath.io/artifact-configuration/examples) and [official XSD](https://app.signpath.io/Web/artifact-configuration/v1.xsd).
3. Protect `main` against unauthorized changes. Set up a [GitHub environment](https://docs.github.com/en/actions/how-tos/deploy/configure-and-manage-deployments/manage-environments) named `signpath-release` with required reviewers and deployment access limited to the `main` branch. Check that the environment really has these rules before adding a token. Configure the following values in **Settings → Environments → signpath-release**.

| Type | Name | Value |
| --- | --- | --- |
| Environment secret | `SIGNPATH_API_TOKEN` | Token issued to the SignPath submitter. Keep it out of repository files, logs and workflow inputs. |
| Environment variable | `SIGNPATH_ORGANIZATION_ID` | Assigned organization ID. |
| Environment variable | `SIGNPATH_PROJECT_SLUG` | Approved project slug. |
| Environment variable | `SIGNPATH_SIGNING_POLICY_SLUG` | Approved signing policy slug with manual approval. |
| Environment variable | `SIGNPATH_ARTIFACT_CONFIGURATION_SLUG` | Slug of the restricted ZIP configuration. |
| Environment variable | `SIGNPATH_SIGNER_SHA256` | SHA-256 of the approved leaf signing certificate, 64 hex digits. Obtain it independently from the approved SignPath certificate. Confirm a replacement before updating this value. |

4. As the last setup step, add **repository variable** `SIGNPATH_ENABLED` with value `true` in **Settings → Secrets and variables → Actions → Variables**. Removing this variable disables future signing runs. Revoke the submitter token in SignPath if its confidentiality is in doubt.

### Release procedure

1. Check that the latest commit on `main` is the reviewed release commit. Run **Windows EXE · SignPath** on `main` with **sign checked**. Confirm the run SHA before approving the environment. The workflow submits the unsigned artifact ID from this run only.
2. In SignPath verify the origin, version, changes and requested files. Approve the signing request within the workflow's one-hour wait. Reject it if anything differs. Investigate any pending security reports before approval.
3. The [verifier](../scripts/signpath/Test-Portable.ps1) checks the expected file set, architecture, metadata, Windows trust, signing certificate fingerprint and timestamp. Only then does the workflow upload `Lumen-Windows-signed-…` and its Windows checksums. A successful unsigned rehearsal alone gives no assurance that signing is configured.
4. Review the signed files and compare their hashes with `SHA256SUMS-Windows.txt`. Create a **new release** from the exact same commit, attach the verified EXEs, [LICENSE](../LICENSE) and [THIRD-PARTY-NOTICES.txt](../THIRD-PARTY-NOTICES.txt), and generate the final release checksums after signing. Add a [Code signing policy](https://github.com/hetagdarchiev/Lumen/blob/main/docs/SIGNPATH.md) link and the approved attribution to the release notes. The workflow leaves publication to a maintainer.
