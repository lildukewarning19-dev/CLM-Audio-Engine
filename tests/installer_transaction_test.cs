// SPDX-License-Identifier: GPL-3.0-only
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ClmSetup;

internal static class InstallerTests {
    private sealed class Fake:IDeployment {
        internal readonly List<string> Calls=new List<string>();
        internal string Fail="",Existing="",Ambiguous="",Restart="",Retain="";
        public void Save(Journal j){Calls.Add("save:"+j.Pending+":"+j.Component+":"+j.Extension+":"+j.Phase);Journal.Decode(j.Encode("owner"),"owner");}
        public string Stage(PackageSpec p){Calls.Add("stage:"+p.Key);if(p.Key==Existing)throw new StageNotNewException("existing");if(p.Key==Ambiguous)throw new IOException("ambiguous");return p.Key=="component"?"oem31.inf":"oem32.inf";}
        public bool Apply(PackageSpec p,string published){Calls.Add("apply:"+p.Key);if(p.Key==Fail)throw new IOException("fail");return p.Key==Restart;}
        public bool Remove(PackageSpec p,string published){Calls.Add("remove:"+p.Key+":"+published);return p.Key!=Retain;}
    }
    private static void Assert(bool b,string why){if(!b)throw new Exception(why);}
    private static void Fail(Action a){bool failed=false;try{a();}catch{failed=true;}Assert(failed,"operation did not fail");}
    public static int Main(){
        var f=new Fake();var j=new Journal();Transaction.Install(f,j);
        Assert(j.Phase=="installed","install phase");
        Assert(f.Calls.Where(s=>s.StartsWith("stage:")||s.StartsWith("apply:")).SequenceEqual(new[]{"stage:component","stage:extension","apply:extension","apply:component"}),"order");
        Assert(Transaction.Rollback(f,j),"rollback complete");
        Assert(f.Calls.Where(s=>s.StartsWith("remove:")).SequenceEqual(new[]{"remove:extension:oem32.inf","remove:component:oem31.inf"}),"reverse removal");
        Assert(j.Component==""&&j.Extension=="","journal cleared");
        f=new Fake{Existing="extension"};j=new Journal();Fail(()=>Transaction.Install(f,j));Assert(j.Pending==""&&j.Component=="oem31.inf"&&j.Extension=="","existing package ownership");Transaction.Rollback(f,j);
        Assert(!f.Calls.Any(s=>s.StartsWith("remove:extension")),"must not remove existing package");
        f=new Fake{Ambiguous="extension"};j=new Journal();Fail(()=>Transaction.Install(f,j));Fail(()=>Transaction.Rollback(f,j));Assert(!f.Calls.Any(s=>s.StartsWith("remove:")),"ambiguous stage denies removal");
        f=new Fake{Fail="extension"};j=new Journal();Fail(()=>Transaction.Install(f,j));Assert(Transaction.Rollback(f,j),"known IDs rollback");
        f=new Fake{Restart="component",Retain="extension"};j=new Journal();Transaction.Install(f,j);Assert(j.Phase=="restart","reboot tracked");Assert(!Transaction.Rollback(f,j),"retain pending removal");Assert(j.Extension=="oem32.inf"&&j.Component=="oem31.inf"&&!f.Calls.Any(s=>s.StartsWith("remove:component")),"dependency rollback stops");
        Fail(()=>Journal.Decode("owner\ninstalled\n\nwdma_usb.inf\noem32.inf\n","owner"));
        Fail(()=>Journal.Decode("other\ninstalled\n\noem31.inf\noem32.inf\n","owner"));
        Fail(()=>Journal.Decode("owner\ninstalled\n\noem31.inf\nOEM31.INF\n","owner"));
        Console.WriteLine("PASS: simulated install order, new-package ownership, existing package rejection, ambiguous-stage block, reverse rollback, restart, and exact OEM journal. No real driver changed.");
        return 0;
    }
}
