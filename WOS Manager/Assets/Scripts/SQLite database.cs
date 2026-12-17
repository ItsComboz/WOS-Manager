using System;
using System.IO;
using SQLite;
using UnityEngine;

/// <summary>
/// Owns the local SQLite connection used by the mobile application.
/// The database is kept in Unity's persistent data directory so it survives
/// app updates and is writable on Android and iOS.
/// </summary>
public sealed class SQLitedatabase : IDisposable
{
    public const string DefaultDatabaseName = "wos-manager.db3";

    public string DatabasePath { get; }
    public SQLiteConnection Connection { get; }

    public SQLitedatabase(string databaseName = DefaultDatabaseName)
    {
        if (string.IsNullOrWhiteSpace(databaseName))
        {
            throw new ArgumentException("A database file name is required.", nameof(databaseName));
        }

        DatabasePath = Path.Combine(Application.persistentDataPath, databaseName);
        Connection = new SQLiteConnection(DatabasePath);
    }

    public void Dispose()
    {
        Connection?.Close();
        Connection?.Dispose();
    }
}
