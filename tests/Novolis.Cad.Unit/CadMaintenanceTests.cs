using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace Novolis.Cad.Unit;

public sealed class CadMaintenanceTests
{
    [Test]
    public async Task SeparateSpansCannotBorrowAnEndBearing()
    {
        var mesh = new CadMesh();
        foreach (float x in new[] { 0f, 2f })
        {
            int start = mesh.Vertices.Count;
            for (int i = 0; i < 8; i++)
                mesh.Vertices.Add([x + (i & 1), (i >> 1) & 1, (i >> 2) & 1]);
            int[] faces = [0,2,3,0,3,1,4,5,7,4,7,6,0,1,5,0,5,4,2,6,7,2,7,3,0,4,6,0,6,2,1,3,7,1,7,5];
            mesh.Indices.AddRange(faces.Select(i => i + start));
        }
        MeshProbe[] supports = [MeshProbe.Box([-1,0,0],[0,1,1]), MeshProbe.Box([1,0,0],[2,1,1]),
            MeshProbe.Box([3,1,0],[4,2,1])]; // edge only at the last end
        var checks = MeshProbe.EndBearings(mesh, supports, 0).ToArray();
        await Assert.That(checks.Length).IsEqualTo(2);
        await Assert.That(checks[0].Start && checks[0].End && checks[1].Start).IsTrue();
        await Assert.That(checks[1].End).IsFalse();
    }

    [Test]
    public async Task ConcurrentPublicationPreservesBothUpdates()
    {
        var temp = Directory.CreateTempSubdirectory();
        string root = Path.Combine(temp.FullName, "live");
        try
        {
            using var entered = new ManualResetEventSlim();
            var first = Task.Run(() => CadPublication.Update(root, stage =>
            {
                entered.Set();
                Thread.Sleep(400);
                File.WriteAllText(Path.Combine(stage, "first"), "1");
            }));
            if (!entered.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            var second = Task.Run(() => CadPublication.Update(root, stage =>
                File.WriteAllText(Path.Combine(stage, "second"), "2")));
            await Task.WhenAll(first, second);
            await Assert.That(Directory.GetFiles(root).Length).IsEqualTo(2);
        }
        finally { temp.Delete(true); }
    }

    [Test]
    public async Task WeldRequiresFaceConnectionAndCompatibleStock()
    {
        var solid=new CadEntity();
        var a=new WeldStock("a","steel",[0,0,0],[1,1,1]);
        var b=new WeldStock("b","steel",[1,0,0],[2,1,1]);
        CadWeldment.Build(solid,[a,b]);
        await Assert.That(solid.MeshIndices!.Count).IsEqualTo(36);
        await Assert.That(solid.MeshVertices!.Count).IsEqualTo(8);
        Reject(()=>CadWeldment.Build(solid,[a,b with { Grade="wood" }]));
        Reject(()=>CadWeldment.Build(solid,[a,b with { Low=[1.001f,0,0] }]));
        Reject(()=>CadWeldment.Build(solid,[a,b with { Low=[1,1,1],High=[2,2,2] }]));
        var grate=CadWeldment.Grating("steel",[0,0,0],2,3,.65f,.08f,.07f,.024f,.016f,.08f);
        CadWeldment.Build(solid,grate);
        await Assert.That(grate.Count).IsEqualTo(40);
        await Assert.That(solid.MeshIndices!.Count>36).IsTrue();
    }

    [Test]
    public async Task NestedPlateRetainsOrientationAndIdentity()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var plate=new CadEntity{Name="plate"};
            CadWeldment.Build(plate,[new("plate","steel",[0,0,0],[1,1,2])]);
            var local=new CadDefinition(Guid.NewGuid(),"unit",[plate]);
            var member=Guid.NewGuid();
            var child=new CadDocument {Definitions=[local],Instances=[new(Guid.NewGuid(),local.Id,"sub",
                [1,0,0],new(){[plate.Id]=member})]};
            string path=Path.Combine(dir.FullName,"sub.cadjson");
            CadDocumentFile.Save(child,path);
            var def=CadAssembly.Import(Guid.NewGuid(),path);
            var placed=Guid.NewGuid();
            var doc=new CadDocument{Definitions=[def],Instances=[new(Guid.NewGuid(),def.Id,"main",
                [0,0,3],new(){[member]=placed},QuarterTurns:1)]};
            string master=Path.Combine(dir.FullName,"main.cadjson");
            CadDocumentFile.Save(doc,master);
            var e=CadDocumentFile.Open(master).Entities.Single();
            await Assert.That(e.Id).IsEqualTo(placed);
            await Assert.That(e.Points![0][2]).IsEqualTo(1.5f);
            await Assert.That(e.Points[1][0]).IsEqualTo(1f);
        }
        finally {dir.Delete(true);}
    }

    static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Invalid revision accepted");
    }

    [Test]
    public async Task SiblingAndInlineDefinitionsRoundTripWithoutBaking()
    {
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var file=Path.Combine(folder.FullName,"assembly.cadjson");
            var source=Path.Combine(folder.FullName,"part.cadjson");
            var box=new CadEntity{Name="panel",Kind="box",Points=[[1,0,0],[.5f,.5f,.5f]]};
            CadDocumentFile.Save(new CadDocument{Entities=[box]},source);
            var definition=CadAssembly.Import(Guid.NewGuid(),source);
            var local=new CadDefinition(Guid.NewGuid(),"local",[box]);
            var id=Guid.NewGuid();
            var doc=new CadDocument{Definitions=[definition,local],Instances=[
                new(Guid.NewGuid(),definition.Id,"left",[2,0,0],new(){[box.Id]=id}),
                new(Guid.NewGuid(),local.Id,"right",[-2,0,0],new(){[box.Id]=Guid.NewGuid()})]};
            CadDocumentFile.Save(doc,file);
            var loaded=CadDocumentFile.Open(file);
            await Assert.That(loaded.Entities.Single(e=>e.Id==id).Points![0][0]).IsEqualTo(3f);
            await Assert.That(loaded.Entities.Single(e=>e.Name=="right-panel").Points![0][0]).IsEqualTo(-1f);
            loaded.Instances![0].Translation[0]=6;
            CadDocumentFile.Save(loaded,file);
            using var raw=JsonDocument.Parse(File.ReadAllBytes(file));
            await Assert.That(raw.RootElement.GetProperty("entities").GetArrayLength()).IsEqualTo(0);
            var again=CadDocumentFile.Open(file);
            await Assert.That(again.Entities.Single(e=>e.Id==id).Points![0][0]).IsEqualTo(7f);
            var missing=CadDocumentFile.Open(file);
            missing.Entities.RemoveAll(entity=>entity.Id==id);
            CadDocumentFile.Save(missing,file);
            var gone=CadDocumentFile.Open(file);
            await Assert.That(gone.Entities.Any(e=>e.Id==id)).IsFalse();
            await Assert.That(gone.Instances).IsNull();
            var compact=new CadDocument{Definitions=[definition,local],Instances=[
                new(Guid.NewGuid(),definition.Id,"left",[6,0,0],new(){[box.Id]=id}),
                new(Guid.NewGuid(),local.Id,"right",[-2,0,0],new(){[box.Id]=Guid.NewGuid()})]};
            CadDocumentFile.Save(compact,file);
            var editable=CadDocumentFile.Open(file);
            editable.Entities.Single(e=>e.Id==id).Points![0][0]=10;
            CadDocumentFile.Save(editable,file);
            var edited=CadDocumentFile.Open(file);
            await Assert.That(edited.Entities.Single(e=>e.Id==id).Points![0][0]).IsEqualTo(10f);
            await Assert.That(edited.Instances).IsNull();
            var hash=CadPublication.Hash(file);
            File.AppendAllText(source," ");
            await Assert.That(CadPublication.Hash(file)).IsEqualTo(hash);
            loaded.Definitions![0]=definition with{Import=source};
            Reject(()=>CadAssembly.Refresh(loaded,file));
        }
        finally {folder.Delete(true);}
    }

    [Test]
    public async Task ImportsResolveFromTheirOwnFileAcrossFolders()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            string part=Path.Combine(dir.CreateSubdirectory("modules/parts").FullName,"panel.cadjson");
            string door=Path.Combine(dir.FullName,"modules","door.cadjson");
            string ship=Path.Combine(dir.CreateSubdirectory("ships/courier").FullName,"ship.cadjson");
            var box=new CadEntity{Name="panel",Kind="box",Points=[[1,0,0],[.5f,.5f,.5f]],Tags=["panel"]};
            CadDocumentFile.Save(new CadDocument{Entities=[box]},part);
            var local=CadAssembly.Import(Guid.NewGuid(),@"parts\panel.cadjson",door);
            var member=Guid.NewGuid();
            CadDocumentFile.Save(new CadDocument{Definitions=[local],Instances=[
                new(Guid.NewGuid(),local.Id,"frame",[0,1,0],new(){[box.Id]=member})]},door);
            var def=CadAssembly.Import(Guid.NewGuid(),door,ship);
            await Assert.That(def.Import).IsEqualTo("../../modules/door.cadjson");
            var room=Guid.NewGuid();
            CadDocumentFile.Save(new CadDocument{Definitions=[def],Instances=[
                new(Guid.NewGuid(),def.Id,"aft",[0,0,2],new(){[member]=Guid.NewGuid()}){Tags=["aft"],SpaceIds=[room]},
                new(Guid.NewGuid(),def.Id,"fore",[0,0,4],new(){[member]=Guid.NewGuid()})]},ship);
            var loaded=CadDocumentFile.Open(ship);
            await Assert.That(loaded.Entities[0].SpaceIds!.Single()).IsEqualTo(room);
            await Assert.That(loaded.Entities[0].Tags!.Contains("aft")).IsTrue();
            await Assert.That(loaded.Entities[1].Tags!.Contains("aft")).IsFalse();
            await Assert.That(loaded.Entities[1].Points![0][2]).IsEqualTo(4f);
            foreach(var invalid in new[]{door,@"C:\folder\door.cadjson",@"\\host\share\door.cadjson","../../door.txt"})
            {
                loaded.Definitions![0]=def with{Import=invalid};
                Reject(()=>CadAssembly.Refresh(loaded,ship));
            }
            File.AppendAllText(part," ");
            Reject(()=>CadDocumentFile.Open(ship));
        }
        finally {dir.Delete(true);}
    }

    [Test]
    public async Task ShipConfigureSaveKeepsImportedMembersCompact()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var part = Path.Combine(dir.FullName, "chair.cadjson");
            var ship = Path.Combine(dir.FullName, "ship.cadjson");
            var box = new CadEntity { Name = "captain-chair", Kind = "box", Points = [[0, 0, 0], [0.4f, 0.4f, 0.4f]], Tags = ["bridge", "captain-chair", "smooth-shading"] };
            CadDocumentFile.Save(new CadDocument { Entities = [box] }, part);
            var definition = CadAssembly.Import(Guid.NewGuid(), part, ship);
            var member = Guid.NewGuid();
            var document = new CadDocument
            {
                Name = "Ship",
                Definitions = [definition],
                Instances = [new(Guid.NewGuid(), definition.Id, "Command chair", [0, 0, 0], new() { [box.Id] = member })],
            };
            document.Layers.AddRange(
            [
                new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000000"), Name = "Hull" },
                new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000001"), Name = "Deck -1" },
                new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000002"), Name = "Deck 0" },
                new CadLayer { Id = Guid.Parse("d2000000-0000-4000-8000-000000000003"), Name = "Deck +1" },
            ]);
            CadDocumentFile.Save(document, ship);
            var loaded = CadDocumentFile.Open(ship);
            await Assert.That(CadClassificationAxes.ClassificationTagsOf(loaded.Entities.Single(entity => entity.Id == member))).Contains("furniture");
            loaded.Properties = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase)
            {
                [CadSemanticRegistry.DocumentPropertyKey] = JsonSerializer.SerializeToElement(new CadSemanticRegistry
                {
                    Assemblies = [new CadSemanticAssembly { Id = "SHIP", DisplayName = "Ship" }],
                    Parts =
                    [
                        new CadSemanticPart
                        {
                            Id = "member",
                            AssemblyId = "SHIP",
                            DisplayName = "captain-chair",
                            EntityId = member,
                        },
                    ],
                }, CadJson.Options),
            };
            CadDocumentFile.Save(loaded, ship);
            using var raw = JsonDocument.Parse(File.ReadAllBytes(ship));
            await Assert.That(raw.RootElement.GetProperty("definitions").GetArrayLength()).IsEqualTo(1);
            await Assert.That(raw.RootElement.GetProperty("instances").GetArrayLength()).IsEqualTo(1);
            await Assert.That(raw.RootElement.GetProperty("entities").GetArrayLength()).IsEqualTo(0);
            var savedIds = raw.RootElement.GetProperty("entities").EnumerateArray()
                .Select(entity => entity.GetProperty("id").GetGuid())
                .ToHashSet();
            if (raw.RootElement.TryGetProperty("properties", out var properties)
                && properties.TryGetProperty("semanticRegistry", out var registry))
            {
                foreach (var savedPart in registry.GetProperty("parts").EnumerateArray())
                {
                    await Assert.That(savedPart.TryGetProperty("entityId", out var entityId)).IsTrue();
                    await Assert.That(savedIds.Contains(entityId.GetGuid())).IsTrue();
                }
            }
        }
        finally { dir.Delete(true); }
    }

    [Test]
    public async Task SaveKeepsMeshWhenSolidKernelRecipeIsMissing()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(dir.FullName, "liner.cadjson");
            var document = new CadDocument
            {
                Entities =
                [
                    new CadEntity
                    {
                        Name = "outfit-CORR_P-liner-inboard",
                        Kind = "mesh",
                        SolidKernel = "fittedProfile",
                        MeshVertices = [[0, 0, 0], [1, 0, 0], [0, 1, 0]],
                        MeshIndices = [0, 1, 2],
                    },
                ],
            };
            CadDocumentFile.Save(document, path);
            using var raw = JsonDocument.Parse(File.ReadAllBytes(path));
            var entity = raw.RootElement.GetProperty("entities")[0];
            await Assert.That(entity.GetProperty("kind").GetString()).IsEqualTo("mesh");
            await Assert.That(entity.TryGetProperty("solidKernel", out _)).IsFalse();
            await Assert.That(entity.GetProperty("meshVertices").GetArrayLength()).IsEqualTo(3);
        }
        finally { dir.Delete(true); }
    }

    [Test]
    public async Task PublicationOverwritesTheLiveTree()
    {
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            string root=Directory.CreateDirectory(Path.Combine(temp.FullName,"products")).FullName;
            string live=Path.Combine(root,"one");
            File.WriteAllText(live,"old");
            File.WriteAllText(Path.Combine(root,"two"),"unchanged");
            CadPublication.Update(root,s=>File.WriteAllText(Path.Combine(s,"one"),"new"));
            await Assert.That(File.ReadAllText(live)).IsEqualTo("new");
            await Assert.That(File.ReadAllText(Path.Combine(root,"two"))).IsEqualTo("unchanged");
            await Assert.That(Directory.GetDirectories(root,"*.stage-*")).IsEmpty();
        }
        finally {temp.Delete(true);}
    }

    [Test]
    public async Task FeatureSourceSurvivesEditsMovesAndCacheLoss()
    {
        var temp=Directory.CreateTempSubdirectory();
        var prior=CadFeatureSolid.CacheOverride.Value;
        try
        {
            string path=Path.Combine(temp.FullName,"part.cadjson");
            CadFeatureSolid.CacheOverride.Value=temp.FullName;
            string[] Files()=>Directory.GetFiles(temp.FullName,"*.bin",SearchOption.AllDirectories);
            var part=new CadEntity();
            var stock=new WeldStock("web","steel",[0,0,0],[1,1,1]);
            CadWeldment.Build(part,[stock]);
            var doc=new CadDocument{Entities=[part]};
            CadQuery.Save(doc,path);
            await Assert.That(File.ReadAllText(path).Contains("meshVertices")).IsFalse();
            var cache=Files().Single();
            var stamp=File.GetLastWriteTimeUtc(cache);
            var loaded=CadQuery.Load(path).Entities.Single();
            await Assert.That(loaded.MeshIndices!.SequenceEqual(part.MeshIndices!)).IsTrue();
            await Assert.That(File.GetLastWriteTimeUtc(cache)).IsEqualTo(stamp);
            File.WriteAllText(cache,"bad");
            CadDocumentXform.Apply(part,new Vector3(5,0,0),0);
            CadQuery.Save(doc,path);
            await Assert.That(Files().Single()).IsEqualTo(cache);
            await Assert.That(new FileInfo(cache).Length>32).IsTrue();
            File.Delete(cache);
            await Assert.That(CadQuery.Load(path).Entities.Single().Points![0][0]).IsEqualTo(5.5f);
            part.Properties!["weldStock"]=JsonSerializer.SerializeToElement(new[]{stock with{High=[2,1,1]}});
            CadFeatureSolid.Rebuild(part);
            await Assert.That(Files().Length).IsEqualTo(2);
            await Assert.That(part.Points![0][0]).IsEqualTo(6f);
            part.MeshVertices![0][1]+=1;
            Reject(()=>CadQuery.Save(doc,path));
            CadFeatureSolid.CacheOverride.Value=path; // A file cannot contain cache entries.
            await Assert.That(CadQuery.Load(path).Entities.Single().Points![0][0]).IsEqualTo(5.5f);
        }
        finally {CadFeatureSolid.CacheOverride.Value=prior;temp.Delete(true);}
    }

    [Test]
    public async Task GratingAndExplicitMeshKeepDistinctSources()
    {
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            var grate=new CadEntity{SolidKernel="grating",Properties=new(){
                ["grating"]=JsonSerializer.SerializeToElement(new CadGrating("steel",[0,0,0],2,3,.65f,.08f,.07f,.024f,.016f,.08f))}};
            CadFeatureSolid.Rebuild(grate);
            var mesh=new CadEntity{Kind="mesh",MeshVertices=[[0,0,0],[1,0,0],[1,1,0]],MeshIndices=[0,1,2]};
            var path=Path.Combine(temp.FullName,"test.cadjson");
            CadQuery.Save(new CadDocument{Entities=[grate,mesh]},path);
            await Assert.That(File.ReadAllText(path).Contains("weldStock")).IsFalse();
            var read=CadQuery.Load(path);
            await Assert.That(read.Entities[0].MeshIndices!.SequenceEqual(grate.MeshIndices!)).IsTrue();
            await Assert.That(read.Entities[1].MeshVertices!.Count).IsEqualTo(3);
        }
        finally {temp.Delete(true);}
    }

    [Test]
    public async Task PreviewTracksPoseAndVisiblePartsAndRecoversFromCorruptCache()
    {
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            var view=new CadTourFrame("test","",Vector3.Zero,0,0);
            var solid=new CadTourSolid([],[],new(0,0,10),Vector3.One,Vector3.One,"panel",Guid.NewGuid());
            var cache=new CadFrameCache(temp.FullName,[solid],"one");
            string Key(CadFrameCache c)=>c.Key(view,800,400,300,"overlay");
            string original=Key(cache);
            await Assert.That(cache.RasterKey(view with{Label="new",Level="1"},800,400,300)).IsEqualTo(cache.RasterKey(view,800,400,300));
            await Assert.That(Key(new(temp.FullName,[solid],"one",_=>"new texture"))==original).IsFalse();
            var behind=solid with{Center=new Vector3(0,0,-10)};
            await Assert.That(Key(new(temp.FullName,[solid,behind],"one"))).IsEqualTo(original);
            await Assert.That(Key(new(temp.FullName,[solid with{Color=Vector3.Zero}],"one"))==original).IsFalse();
            await Assert.That(Key(new(temp.FullName,[solid],"two"))==original).IsFalse();
            await Assert.That(cache.Key(view with{Yaw=5},800,400,300,"overlay")==original).IsFalse();
            var output=Path.Combine(temp.FullName,"out.png");
            static void Render(string p)=>File.WriteAllText(p,"pixels");
            await Assert.That(cache.Render(original,output,Render)).IsFalse();
            await Assert.That(cache.Render(original,output,Render)).IsTrue();
            File.WriteAllText(Path.Combine(temp.FullName,original+".png"),"broken");
            await Assert.That(cache.Render(original,output,Render)).IsFalse();
        }
        finally {temp.Delete(true);}
    }
}
