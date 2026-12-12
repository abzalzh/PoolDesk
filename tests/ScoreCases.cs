using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

partial class TestRunner
{
    static byte[] ScoresFixture(string hash, int version = 20250107, bool ambiguous = false)
    {
        using var file = new MemoryStream();
        using var w = new BinaryWriter(file, Encoding.UTF8, true);
        void Str(string s) { w.Write((byte)11); w.Write(s); }
        w.Write(version); w.Write(1); Str(hash); w.Write(5);
        foreach (int mods in new[] { 8, 8, 536870912 | 64 | 512, 8388608, 128 })
        {
            w.Write((byte)0); w.Write(20240601); Str(ambiguous ? new string('f', 32) : hash);
            Str("Игрок & 星"); Str(new string('1', 32));
            foreach (ushort n in new ushort[]{ 90, 6, 3, 8, 0, 1 }) w.Write(n);
            w.Write(123456); w.Write((ushort)98); w.Write(false); w.Write(mods);
            w.Write((byte)0); w.Write(new DateTime(2024, 7, 7, 1, 2, 3, DateTimeKind.Utc).Ticks);
            w.Write(-1); w.Write(1234567890123L);
            if (mods == 8388608) w.Write(1.0);
        }
        return file.ToArray();
    }

    static void ScoreCases()
    {
        string game = Game("scores-game"), file = Path.Combine(game,"scores.db");
        var chart = Chart(417);
        var project = TrainingProject.Create("Scores");
        var pool = new Pool { Name="Test", Stages=new(){ new Stage{Name="F",Maps=new(){chart}} } };
        project.ImportPool(pool);
        var bytes = ScoresFixture(chart.Checksum);
        Test("scores.db snapshot, identity, timestamp, mods, accuracy, scoring profiles and repeat", () =>
        {
            File.WriteAllBytes(file, bytes);
            var p = LocalScores.Preview(game, project, default);
            Check(p.Results.Count == 2 && p.Unsupported == 2 && p.Duplicates == 1, "import filters");
            var a = p.Results.First().Attempt;
            Check(a.SourcePlayer == "Игрок & 星" && a.Mods=="HD" && a.Misses==1 && a.Combo==98 && a.Accuracy==92.5m && a.Score==123456, "parsed fields");
            Check(a.Time.ToString("u")=="2024-07-07 01:02:03Z" && a.Scoring=="Stable ScoreV1" && p.Results.Last().Attempt.Scoring=="Stable ScoreV2" && p.Results.Last().Attempt.Mods=="NC","date or profile");
            Check(project.Attempts.Count==0,"preview changed project");
            foreach(var item in p.Results){ item.Attempt.PlayerId=project.Players[0].Id;project.Attempts.Add(item.Attempt); }
            project.Save();
            Check(LocalScores.Preview(game,TrainingProject.Read(project.FileName),default).Results.Count==0,"imported twice");
            Check(File.ReadAllBytes(file).SequenceEqual(bytes) && Directory.GetFiles(AppPaths.Root,"scores-*.tmp").Length==0,"temporary copy or source modified");
        });
        Test("scores.db invalid version, invalid date, truncation, trailing bytes, cancellation and mismatched hashes", () =>
        {
            foreach(var bad in new[]{ ScoresFixture(chart.Checksum, 20261441), ScoresFixture(chart.Checksum, 20270101), ScoresFixture(chart.Checksum, 20101201),
                bytes[..^1], bytes[..8], bytes.Concat(new byte[]{0}).ToArray() })
            {
                File.WriteAllBytes(file,bad); Fails(()=>LocalScores.Preview(game,project,default));
            }
            File.WriteAllBytes(file,ScoresFixture(chart.Checksum,ambiguous:true));
            Fails(()=>LocalScores.Preview(game,project,new CancellationToken(true)));
            Check(LocalScores.Preview(game,project,default).Unsupported==5 && Directory.GetFiles(AppPaths.Root,"scores-*.tmp").Length==0,"mismatch or leaked snapshot");
        });
        Test("changed practice MD5 archives the old slot and preserves attempts, ambiguous scores are skipped", () =>
        {
            chart.Checksum=new string('b',32); project.ImportPool(pool);
            Check(project.Slots.First().Archived && project.Attempts.All(a=>a.SlotId==project.Slots.First().Id),"old attempts reassigned");
            pool.Stages[0].Maps.Add(new Chart{Id=chart.Id, Set=chart.Set, Checksum=chart.Checksum, Slot="HD2", Difficulty="Test", Song="Demo"});
            project.ImportPool(pool);File.WriteAllBytes(file,ScoresFixture(chart.Checksum));
            Check(LocalScores.Preview(game,project,default).Ambiguous==5,"guessed slot");
            var older = TrainingProject.Read(project.FileName);
            project.Save(); older.Name = "Changed"; Fails(older.Save);
            Check(older.Unsaved && !project.Unsaved, "save conflict hidden");
        });
    }
}
