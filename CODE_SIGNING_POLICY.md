# Code signing policy

**Status: not signed; no sponsorship accepted.** CLM seeks free open-source
signing. SignPath Foundation is a prospective provider, not a current signer.
We will not claim that its standard OV signing covers the Microsoft hardware
submission, catalog and any required PE trust signatures for an APO.

## Proposed roles
- Repository maintainers: the owner and trusted maintainers of the public project.
- Reviewers: maintainers review outside changes before merging.
- Approvers: the owner or designated trusted maintainers authorize signing.
- All signing/repository team members must use MFA. The owner confirms actual
  role membership and MFA before enrollment.

## Provenance and release controls
- Signed files must originate from auditable source and reviewed automated builds.
- Do not upload private keys, signing tokens or credentials to the repository.
- A successful development build does not authorize device installation.
- No production installer until the device package is qualified, official
  signatures are verified, physical playback/capture behavior and rollback
  are tested, and the publisher approves the release.
- No test-mode/unsigned registration, security bypasses or unqualified device
  modifications.
- Privacy policy: [PRIVACY.md](PRIVACY.md).

If accepted, we will update this policy with the provider's required attribution,
actual roles and approved pipeline before distributing signed releases.

Provider terms: https://signpath.org/terms.html
Microsoft hardware submission: https://learn.microsoft.com/windows-hardware/drivers/dashboard/
