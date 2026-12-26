// SPDX-License-Identifier: GPL-3.0-only
// Public CI configuration: cannot install, even if built with all native code.
namespace ClmSetup {
    internal static class ReleaseConfig {
        internal const bool Approved=false;
        internal const string Mode="pending",Owner="",SourceCommit="",WindowsBuild="",BaseDriverVersion="",SetupSigner="";
        internal static readonly PayloadFile[] Files=new PayloadFile[0];
    }
}
