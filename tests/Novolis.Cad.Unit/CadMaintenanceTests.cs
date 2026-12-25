using System.Numerics;
using System.Text.Json;
using Novolis.Cad.Primitives;
using Novolis.Cad.Query;

namespace Novolis.Cad.Unit;

public sealed class CadMaintenanceTests
{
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
            again.Entities[0].Points![0][0]=10;
            Reject(()=>CadDocumentFile.Save(again,file));
            var hash=CadPublication.Hash(file);
            File.AppendAllText(source," ");
            Reject(()=>CadDocumentFile.Open(file));
            Reject(()=>CadDocumentFile.Save(loaded,file));
            await Assert.That(CadPublication.Hash(file)).IsEqualTo(hash);
            loaded.Definitions![0]=definition with{Import="../part.cadjson"};
            Reject(()=>CadAssembly.Refresh(loaded,file));
        }
        finally {folder.Delete(true);}
    }

    [Test]
    public async Task PublicationPreservesOtherProductsAndRollsBackOnFailure()
    {
        var temp=Directory.CreateTempSubdirectory();
        try
        {
            string root=Directory.CreateDirectory(Path.Combine(temp.FullName,"products")).FullName;
            string live=Path.Combine(root,"one");
            File.WriteAllText(live,"old");
            File.WriteAllText(Path.Combine(root,"two"),"unchanged");
            Reject(()=>CadPublication.Update(root,s=>{
                File.WriteAllText(Path.Combine(s,"one"),"bad");
                throw new InvalidDataException();
            }));
            await Assert.That(File.ReadAllText(live)).IsEqualTo("old");
            CadPublication.Update(root,s=>File.WriteAllText(Path.Combine(s,"one"),"new"));
            await Assert.That(File.ReadAllText(live)).IsEqualTo("new");
            await Assert.That(File.ReadAllText(Path.Combine(root,"two"))).IsEqualTo("unchanged");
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
