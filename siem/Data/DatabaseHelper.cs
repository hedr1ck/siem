using MySqlConnector;

namespace siem.Data;

/// <summary>
/// Opens connections to the MySQL database configured in ConnectionStrings:DefaultConnection.
/// </summary>
public class DatabaseHelper
{
    private readonly string _connectionString;

    public DatabaseHelper(IConfiguration configuration)
    {
        var connStr = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connStr))
        {
            throw new InvalidOperationException("Database connection string is missing.");
        }

        _connectionString = connStr;
    }

    /// <summary>
    /// Creates and opens a new MySQL connection.
    /// </summary>
    public async Task<MySqlConnection> OpenConnectionAsync()
    {
        var connection = new MySqlConnection(_connectionString);
        await connection.OpenAsync();
        return connection;
    }
}
