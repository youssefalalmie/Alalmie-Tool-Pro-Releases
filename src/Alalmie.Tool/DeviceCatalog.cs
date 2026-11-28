using Microsoft.Data.Sqlite;
using System.IO;
namespace Alalmie.Tool;
public static class DeviceCatalog
{
    public sealed record Entry(string Brand,string Model,string Chipset);
    private static async Task<SqliteConnection> OpenAsync()
    {
        var folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"AlalmieToolPro");
        Directory.CreateDirectory(folder);
        var db=new SqliteConnection(new SqliteConnectionStringBuilder { DataSource=Path.Combine(folder,"devices.db") }.ToString());
        try {
            await db.OpenAsync();
            using var cmd=db.CreateCommand();
            cmd.CommandText="CREATE TABLE IF NOT EXISTS devices (brand TEXT NOT NULL COLLATE NOCASE, model TEXT NOT NULL COLLATE NOCASE, chipset TEXT NOT NULL, PRIMARY KEY(brand,model));";
            await cmd.ExecuteNonQueryAsync();
            return db;
        } catch { await db.DisposeAsync(); throw; }
    }
    public static async Task SaveAsync(Entry entry)
    {
        if(string.IsNullOrWhiteSpace(entry.Brand)||string.IsNullOrWhiteSpace(entry.Model)) throw new ArgumentException("Brand and model are required.");
        await using var db=await OpenAsync();
        using var cmd=db.CreateCommand();
        cmd.CommandText="INSERT INTO devices(brand,model,chipset) VALUES($b,$m,$c) ON CONFLICT(brand,model) DO UPDATE SET chipset=excluded.chipset";
        cmd.Parameters.AddWithValue("$b",entry.Brand.Trim()); cmd.Parameters.AddWithValue("$m",entry.Model.Trim()); cmd.Parameters.AddWithValue("$c",entry.Chipset.Trim());
        await cmd.ExecuteNonQueryAsync();
    }
    public static async Task<bool> DeleteAsync(string brand, string model)
    {
        if (string.IsNullOrWhiteSpace(brand) || string.IsNullOrWhiteSpace(model))
            throw new ArgumentException("Brand and model are required.");
        await using var db = await OpenAsync();
        using var cmd = db.CreateCommand();
        cmd.CommandText = "DELETE FROM devices WHERE brand=$b AND model=$m";
        cmd.Parameters.AddWithValue("$b", brand.Trim());
        cmd.Parameters.AddWithValue("$m", model.Trim());
        return await cmd.ExecuteNonQueryAsync() > 0;
    }

    public static async Task<List<Entry>> SearchAsync(string query, int limit = 500)
    {
        await using var db=await OpenAsync();
        using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT brand,model,chipset FROM devices WHERE instr(lower(brand||' '||model||' '||chipset),lower($q))>0 OR $q='' ORDER BY brand,model LIMIT $limit";
        cmd.Parameters.AddWithValue("$q",query.Trim());
        cmd.Parameters.AddWithValue("$limit", limit);
        using var reader=await cmd.ExecuteReaderAsync();
        var results=new List<Entry>();
        while(await reader.ReadAsync()) results.Add(new Entry(reader.GetString(0),reader.GetString(1),reader.GetString(2)));
        return results;
    }
}