using System.Configuration;
using System.Data.Entity.Core.EntityClient;
using System.Data.SqlClient;

namespace AeroportSchedule.Services
{
    /// <summary>
    /// Прямой доступ к SQL Server без EDMX.
    /// Строка соединения берётся из уже существующего подключения
    /// AirportScheduleDBEntities (из App.config), поэтому ничего в App.config
    /// менять не нужно. Новые таблицы (AppUser, ChangeRequest, ChangeLog)
    /// сознательно не добавлены в EDMX-модель — для них используется ADO.NET.
    /// </summary>
    public static class Db
    {
        public static string ConnectionString { get; }

        static Db()
        {
            var entityCs = ConfigurationManager.ConnectionStrings["AirportScheduleDBEntities"];
            ConnectionString = new EntityConnectionStringBuilder(entityCs.ConnectionString).ProviderConnectionString;
        }

        public static SqlConnection Open()
        {
            var conn = new SqlConnection(ConnectionString);
            conn.Open();
            return conn;
        }
    }
}
