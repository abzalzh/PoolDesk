using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;

partial class TestRunner
{
    static void SyncCases()
    {
        Pool Source() => new() { Name="Sync", Tournament=true, Source="https://osucollector.com/tournaments/9910",
            Stages=new() { new Stage { Name="F", Maps=new() { Chart(1), Chart(2), Chart(3), Chart(4) } } } };
        Test("Smart Sync compares stages, slots, IDs, set IDs and hashes, preview renders", () =>
        {
            var pool=Source();
            var old=PoolSnapshot.Capture(pool);
            var stage=pool.Stages.Single();
            stage.Maps[0].Set++;
            stage.Maps[1].Id++;
            stage.Maps[2].Checksum=new string('1',32);
            stage.Maps[3].Slot="HD1";
            pool.Stages.Add(new Stage {Name="GF",Maps=new(){Chart(8)}});
            var changes=old.Compare(PoolSnapshot.Capture(pool));
            Check(changes.Count(c=>c.Type==PoolSnapshot.Kind.Added)==2 && changes.Count(c=>c.Type==PoolSnapshot.Kind.Replaced)==2 &&
                changes.Count(c=>c.Type==PoolSnapshot.Kind.Removed)==1 && changes.Count(c=>c.Type==PoolSnapshot.Kind.Version)==1,"changes incorrect");
            using var dialog=new SyncDialog("F & GF",changes,1) {StartPosition=FormStartPosition.Manual, Location=new Point(-14000,-14000),ShowInTaskbar=false};
            dialog.Show(); Application.DoEvents(); Check(!dialog.RemoveOld && Descendants(dialog).OfType<DataGridView>().Single().RowCount==6,"removal default");
            Snap(dialog,"smart-sync");dialog.Close();
        });
        Test("Smart Sync keeps personal memberships, saves backup, restores removed hashes, never deletes Songs", () =>
        {
            string game=Game("sync"),songs=Stable.Songs(game);
            var pool=Source(); var stage=pool.Stages[0]; var guard=FixtureGuard(game);
            for(int i=1;i<=5;i++)File.WriteAllBytes(Path.Combine(songs,i+".osu"),Map(i));
            CollectionStore.Mutate(game,3,d=>CollectionStore.Add(d,"Final",new[]{Chart(2).Checksum}),null,guard);
            InstallReceipt Install(PoolSnapshot snapshot, SyncRequest update=null) => Pump(System.Threading.Tasks.Task.Run(() =>
                new InstallEngine(new(), assertClosed:guard).Run(pool,stage,stage.Maps,game,Dir("sync-cache"),"Final",
                    LocalInventory.Scan(songs,default,_=>{}),new(),default,null,snapshot:snapshot,update:update)));
            var initial=Install(PoolSnapshot.Capture(pool));
            var repeated=Install(PoolSnapshot.Capture(pool));
            Check(repeated.Snapshot.Owned.ToHashSet().SetEquals(initial.Snapshot.Owned), "repeat forgot ownership");
            initial=repeated;
            CollectionStore.Mutate(game,3,d=>CollectionStore.Add(d,"Final",new[]{Chart(77).Checksum}),null,guard);
            var before=SmartSync.Latest(pool,game).Single();stage.Maps=new(){Chart(5)};
            var next=PoolSnapshot.Capture(pool);
            var remove=SyncRequest.Candidates(before.Snapshot,next,new[]{ Chart(3).Checksum });
            Check(remove.ToHashSet().SetEquals(new[]{Chart(1).Checksum,Chart(4).Checksum}),"non-owned removals");
            var request=new SyncRequest{PriorId=initial.Id,Before=InstallHistory.DbSha(game),Remove=remove};
            string originalHash=request.Before;
            var result=Install(next,request);
            bool Has(params int[] ids) => CollectionStore.Load(game).Entries.Single().Hashes.ToHashSet().SetEquals(ids.Select(i=>Chart(i).Checksum));
            Check(Has(2,3,5,77) && Directory.GetFiles(game,"*.bak").Length>0, "sync dropped personal entries");
            InstallHistory.Undo(result,false,3,guard);
            Check(InstallHistory.DbSha(game)==originalHash, "undo reordered the collection");
            Check(Has(1,2,3,4,77) && Directory.GetFiles(songs,"*.osu").Length==5 && SmartSync.Latest(pool,game).Single().Id==initial.Id, "rollback");
            request.Before="changed";Fails(()=>Install(next,request));Check(Has(1,2,3,4,77),"stale preview modified DB");
        });
    }
}
