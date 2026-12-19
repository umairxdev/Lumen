using Microsoft.Data.Sqlite;

namespace Lumen.Core;

public sealed partial class Notebook
{
    public Note[] Snapshot(CancellationToken token=default)
    {
        using var db=Connect();
        return LoadSnapshot(db,null,token);
    }
    static Note[] LoadSnapshot(SqliteConnection db,SqliteTransaction? transaction,CancellationToken token)
    {
        using var cmd=db.CreateCommand();
        cmd.Transaction=transaction;
        cmd.CommandText="""
            SELECT id,body,pinned,modified FROM notes
            WHERE NOT EXISTS(SELECT 1 FROM trash WHERE note=notes.id) ORDER BY id
            """;
        using var rows=cmd.ExecuteReader();
        var result=new List<Note>();
        while(rows.Read())
        {
            token.ThrowIfCancellationRequested();
            result.Add(new(rows.GetString(0),rows.GetString(1),rows.GetBoolean(2),rows.GetInt64(3)));
        }
        return [..result];
    }

    public bool Committed(string transactionId)
    {
        using var db=Connect();using var command=db.CreateCommand();
        command.CommandText="SELECT name FROM sqlite_master WHERE type='table' AND name='lastImport'";
        if(command.ExecuteScalar()==null)return false;
        command.CommandText="SELECT transactionId FROM lastImport LIMIT 1";
        return (string?)command.ExecuteScalar()==transactionId;
    }

    public void Transfer(string transactionId,Note[] expected,Note[] replacement,Action storeFiles)
    {
        lock(write)
        {
            using var db=Connect();
            using var tx=db.BeginTransaction();
            var live=LoadSnapshot(db,tx,default).ToDictionary(n=>n.Id);
            if(expected.Length!=live.Count || expected.Any(n=>live.GetValueOrDefault(n.Id)!=n))
                throw new InvalidOperationException("Notes changed after the preview. Review the current changes again.");
            using var cmd=db.CreateCommand();cmd.Transaction=tx;
            cmd.CommandText="""
                CREATE TABLE IF NOT EXISTS lastImport(transactionId TEXT NOT NULL);
                DELETE FROM lastImport;
                INSERT INTO lastImport(transactionId) VALUES($transaction);
                """;
            cmd.Parameters.AddWithValue("$transaction",transactionId);cmd.ExecuteNonQuery();
            cmd.Parameters.Clear();
            cmd.CommandText="""
                INSERT INTO versions(note,body,at) SELECT id,body,modified FROM notes WHERE id=$id AND body<>$body;
                DELETE FROM versions WHERE note=$id AND revision NOT IN
                    (SELECT revision FROM versions WHERE note=$id ORDER BY revision DESC LIMIT 50);
                DELETE FROM trash WHERE note=$id;
                DELETE FROM removedNotes WHERE id=$id;
                INSERT INTO notes(id,body,pinned,modified,previous) VALUES($id,$body,$pin,$modified,NULL)
                ON CONFLICT(id) DO UPDATE SET
                    previous=CASE WHEN notes.body<>excluded.body THEN notes.body ELSE notes.previous END,
                    body=excluded.body,pinned=excluded.pinned,modified=excluded.modified;
                """;
            var id=cmd.Parameters.Add("$id",SqliteType.Text);
            var body=cmd.Parameters.Add("$body",SqliteType.Text);
            var pin=cmd.Parameters.Add("$pin",SqliteType.Integer);
            var modified=cmd.Parameters.Add("$modified",SqliteType.Integer);
            foreach(var item in replacement)
            {
                if(live.Remove(item.Id,out var before) && before==item)continue;
                id.Value=item.Id;body.Value=item.Body;pin.Value=item.Pinned;modified.Value=item.Modified;
                cmd.ExecuteNonQuery();
            }
            // Remote deletions remain recoverable in local Trash.
            cmd.Parameters.Clear();
            cmd.CommandText="INSERT OR REPLACE INTO trash(note,removed) VALUES($id,$time)";
            id=cmd.Parameters.Add("$id",SqliteType.Text);
            cmd.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            foreach(string key in live.Keys){id.Value=key;cmd.ExecuteNonQuery();}
            storeFiles();
            tx.Commit();
        }
    }
}
