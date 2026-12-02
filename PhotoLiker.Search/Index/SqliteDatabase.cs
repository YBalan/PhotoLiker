using Microsoft.Data.Sqlite;

namespace PhotoLiker.Search
{
    /// <summary>What the index of the photos and the catalog of the videos (which is in PhotoLiker.Video and has the same ways) do with their SQLite file in the same way.</summary>
    internal static class SqliteDatabase
    {
        /// <summary>
        /// Opens the file for reading and writing (made, with its folder, when it is not there). Without the pool of connections, so that the file is let go of when the connection is
        /// disposed (an index that is being moved, exported or deleted must not still be held open).
        /// </summary>
        public static SqliteConnection Open(string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            var db = new SqliteConnection($"Data Source={file};Pooling=False");
            db.Open();
            return db;
        }

        /// <summary>
        /// The settings both files have: the write-ahead log and normal synchronization (quick writes: what is in the file is a cache that can be made again), foreign keys on, and the table
        /// of what the file says about itself (the version of its layout, see <c>PrepareSchema</c> of each).
        /// </summary>
        public static void Configure(SqliteConnection db)
        {
            Execute(db, "PRAGMA journal_mode = WAL");
            Execute(db, "PRAGMA synchronous = NORMAL");
            Execute(db, "PRAGMA foreign_keys = ON");
            Execute(db, "CREATE TABLE IF NOT EXISTS meta (key TEXT PRIMARY KEY, value TEXT NOT NULL)");
        }

        /// <summary>Runs a statement that returns nothing, with its named parameters.</summary>
        public static void Execute(SqliteConnection db, string sql, params (string Name, object Value)[] parameters)
        {
            using var command = db.CreateCommand();
            command.CommandText = sql;
            foreach (var (name, value) in parameters)
                command.Parameters.AddWithValue(name, value);
            command.ExecuteNonQuery();
        }
    }
}
