using Dapper;
using Microsoft.Data.Sqlite;
using Starlight.Launcher.Services.ContentManagement;

namespace Starlight.Launcher.Tests;

public sealed class ContentCompactionTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"content-compaction-{Guid.NewGuid():N}.db");
    private readonly SqliteConnection _con;

    public ContentCompactionTests()
    {
        _con = new SqliteConnection($"Data Source={_path};Pooling=False");
        _con.Open();
    }

    public void Dispose()
    {
        _con.Dispose();
        File.Delete(_path);
    }

    [Theory]
    [InlineData("INCREMENTAL")]
    [InlineData("NONE")]
    public void Compaction_FreesAtLeastEstimatedSpace(string autoVacuum)
    {
        _ = _con.Execute($"PRAGMA auto_vacuum = {autoVacuum}");
        _ = _con.Execute("CREATE TABLE Blob (Id INTEGER PRIMARY KEY, Data BLOB)");
        for (var i = 0; i < 20; i++)
            _ = _con.Execute("INSERT INTO Blob (Data) VALUES (randomblob(100000))");

        Assert.Equal(0, ContentManager.GetReclaimableBytes(_con));

        _ = _con.Execute("DELETE FROM Blob WHERE Id <= 10");
        var estimate = ContentManager.GetReclaimableBytes(_con);
        Assert.InRange(estimate, 900_000, 1_100_000);

        var before = new FileInfo(_path).Length;
        if (autoVacuum == "INCREMENTAL")
            ContentManager.ReleaseFreePages(_con);
        else
            ContentManager.FullVacuum(_con);

        Assert.Equal(0, ContentManager.GetReclaimableBytes(_con));
        Assert.True(before - new FileInfo(_path).Length >= estimate * 0.99);
        Assert.Equal(10, _con.ExecuteScalar<long>("SELECT COUNT(*) FROM Blob"));
    }
}
