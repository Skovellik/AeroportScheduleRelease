using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Globalization;
using System.Text;

namespace AeroportSchedule.Services
{
    public class ChangeRequestInfo
    {
        public int RequestID { get; set; }
        public string ActionType { get; set; }
        public int? EntityID { get; set; }
        public string FlightNumber { get; set; }
        public string Summary { get; set; }
        public string Payload { get; set; }
        public string CreatedByName { get; set; }
        public DateTime CreatedAt { get; set; }
        public string Status { get; set; }
        public string ReviewerName { get; set; }
        public DateTime? ReviewedAt { get; set; }
        public string ReviewComment { get; set; }
    }

    public class LogEntry
    {
        public int LogID { get; set; }
        public DateTime CreatedAt { get; set; }
        public string PerformedByName { get; set; }
        public string Action { get; set; }
        public string EntityType { get; set; }
        public int? EntityID { get; set; }
        public string Details { get; set; }
    }

    /// <summary>
    /// Заявки на изменение/архивирование рейсов и журнал изменений.
    /// Таблицы ChangeRequest и ChangeLog не входят в EDMX-модель,
    /// поэтому вся работа ведётся через ADO.NET.
    /// Формат Payload: строки "Поле=Значение" через разделитель "|".
    /// </summary>
    public static class ChangeService
    {
        private static readonly CultureInfo Iso = CultureInfo.InvariantCulture;

        // ---------- Payload ----------

        private static string Clean(string value)
        {
            value = (value ?? "").Trim();
            return value.Replace("|", " ").Replace("\r", " ").Replace("\n", " ");
        }

        public static string SerializeFlight(Flight flight)
        {
            var sb = new StringBuilder();
            sb.Append("FlightNumber=").Append(Clean(flight.FlightNumber));
            sb.Append("|AirlineID=").Append(flight.AirlineID);
            sb.Append("|AircraftID=").Append(flight.AircraftID.HasValue ? flight.AircraftID.Value.ToString() : "");
            sb.Append("|DepartureAirportID=").Append(flight.DepartureAirportID);
            sb.Append("|ArrivalAirportID=").Append(flight.ArrivalAirportID);
            sb.Append("|DepartureTime=").Append(flight.DepartureTime.ToString("yyyy-MM-dd HH:mm:ss", Iso));
            sb.Append("|ArrivalTime=").Append(flight.ArrivalTime.ToString("yyyy-MM-dd HH:mm:ss", Iso));
            sb.Append("|Status=").Append(Clean(flight.Status));
            sb.Append("|GateNumber=").Append(Clean(flight.GateNumber));
            return sb.ToString();
        }

        private static string ParseField(string payload, string name)
        {
            foreach (var part in (payload ?? "").Split('|'))
            {
                var kv = part.Split(new[] { '=' }, 2);
                if (kv.Length == 2 && kv[0] == name)
                    return kv[1];
            }
            return null;
        }

        private static DateTime? ParseDateTime(string value)
        {
            DateTime dt;
            if (DateTime.TryParse(value, Iso, DateTimeStyles.None, out dt))
                return dt;
            return null;
        }

        private static string BuildSummary(string actionType, string payload)
        {
            var number = ParseField(payload, "FlightNumber") ?? "—";

            if (actionType == "Архив")
                return "Архивирование рейса " + number;

            var summary = "Изменение рейса " + number;
            var dep = ParseDateTime(ParseField(payload, "DepartureTime"));
            if (dep.HasValue)
                summary += " · вылет " + dep.Value.ToString("dd.MM.yyyy HH:mm");
            var status = ParseField(payload, "Status");
            if (!string.IsNullOrEmpty(status))
                summary += " · статус «" + status + "»";
            return summary;
        }

        // ---------- Заявки от работника ----------

        public static void SubmitFlightChange(Flight flight, int? flightId)
        {
            using (var conn = Db.Open())
            using (var cmd = new SqlCommand(
                "INSERT INTO dbo.ChangeRequest (EntityType, EntityID, ActionType, Payload, " +
                "CreatedByUserID, CreatedByName, CreatedAt, Status) " +
                "VALUES (N'Flight', @id, N'Изменение', @payload, @uid, @uname, GETDATE(), N'На рассмотрении')", conn))
            {
                cmd.Parameters.Add("@id", SqlDbType.Int).Value =
                    flightId.HasValue ? (object)flightId.Value : DBNull.Value;
                cmd.Parameters.AddWithValue("@payload", SerializeFlight(flight));
                cmd.Parameters.Add("@uid", SqlDbType.Int).Value = Session.UserID;
                cmd.Parameters.AddWithValue("@uname", Session.FullName);
                cmd.ExecuteNonQuery();
            }
        }

        public static void SubmitArchive(int flightId, string flightNumber)
        {
            using (var conn = Db.Open())
            using (var cmd = new SqlCommand(
                "INSERT INTO dbo.ChangeRequest (EntityType, EntityID, ActionType, Payload, " +
                "CreatedByUserID, CreatedByName, CreatedAt, Status) " +
                "VALUES (N'Flight', @id, N'Архив', @payload, @uid, @uname, GETDATE(), N'На рассмотрении')", conn))
            {
                cmd.Parameters.Add("@id", SqlDbType.Int).Value = flightId;
                cmd.Parameters.AddWithValue("@payload", "FlightNumber=" + Clean(flightNumber));
                cmd.Parameters.Add("@uid", SqlDbType.Int).Value = Session.UserID;
                cmd.Parameters.AddWithValue("@uname", Session.FullName);
                cmd.ExecuteNonQuery();
            }
        }

        public static List<ChangeRequestInfo> GetRequests(string statusFilter)
        {
            var requests = new List<ChangeRequestInfo>();
            var filtered = !string.IsNullOrEmpty(statusFilter) && statusFilter != "Все";

            var sql =
                "SELECT RequestID, ActionType, EntityID, Payload, CreatedByName, CreatedAt, " +
                "       Status, ReviewerName, ReviewedAt, ReviewComment " +
                "FROM dbo.ChangeRequest";
            if (filtered)
                sql += " WHERE Status = @st";
            sql += " ORDER BY (CASE WHEN Status = N'На рассмотрении' THEN 0 ELSE 1 END), CreatedAt DESC";

            using (var conn = Db.Open())
            using (var cmd = new SqlCommand(sql, conn))
            {
                if (filtered)
                    cmd.Parameters.AddWithValue("@st", statusFilter);

                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        var info = new ChangeRequestInfo
                        {
                            RequestID = reader.GetInt32(0),
                            ActionType = reader.GetString(1),
                            EntityID = reader.IsDBNull(2) ? (int?)null : reader.GetInt32(2),
                            Payload = reader.GetString(3),
                            CreatedByName = reader.GetString(4),
                            CreatedAt = reader.GetDateTime(5),
                            Status = reader.GetString(6),
                            ReviewerName = reader.IsDBNull(7) ? null : reader.GetString(7),
                            ReviewedAt = reader.IsDBNull(8) ? (DateTime?)null : reader.GetDateTime(8),
                            ReviewComment = reader.IsDBNull(9) ? null : reader.GetString(9)
                        };
                        info.FlightNumber = ParseField(info.Payload, "FlightNumber") ?? "—";
                        info.Summary = BuildSummary(info.ActionType, info.Payload);
                        requests.Add(info);
                    }
                }
            }
            return requests;
        }

        public static int GetPendingCount()
        {
            using (var conn = Db.Open())
            using (var cmd = new SqlCommand(
                "SELECT COUNT(*) FROM dbo.ChangeRequest WHERE Status = N'На рассмотрении'", conn))
            {
                return (int)cmd.ExecuteScalar();
            }
        }

        /// <summary>Одобрить заявку: применить изменения и записать их в журнал. null — успех.</summary>
        public static string Approve(int requestId)
        {
            ChangeRequestInfo req;

            using (var conn = Db.Open())
            {
                using (var cmd = new SqlCommand(
                    "SELECT ActionType, EntityID, Payload, Status FROM dbo.ChangeRequest WHERE RequestID = @id", conn))
                {
                    cmd.Parameters.Add("@id", SqlDbType.Int).Value = requestId;
                    using (var reader = cmd.ExecuteReader())
                    {
                        if (!reader.Read())
                            return "Заявка не найдена.";
                        if (reader.GetString(3) != "На рассмотрении")
                            return "Заявка уже рассмотрена.";
                        req = new ChangeRequestInfo
                        {
                            RequestID = requestId,
                            ActionType = reader.GetString(0),
                            EntityID = reader.IsDBNull(1) ? (int?)null : reader.GetInt32(1),
                            Payload = reader.GetString(2)
                        };
                    }
                }

                req.FlightNumber = ParseField(req.Payload, "FlightNumber") ?? "—";

                var tx = conn.BeginTransaction();
                try
                {
                    string error = req.ActionType == "Архив"
                        ? ApplyArchive(conn, tx, req)
                        : ApplyFlightChange(conn, tx, req);

                    if (error != null)
                    {
                        tx.Rollback();
                        return error;
                    }

                    using (var cmd = new SqlCommand(
                        "UPDATE dbo.ChangeRequest SET Status = N'Одобрено', ReviewerName = @rn, " +
                        "ReviewedAt = GETDATE() WHERE RequestID = @id", conn, tx))
                    {
                        cmd.Parameters.AddWithValue("@rn", Session.FullName);
                        cmd.Parameters.Add("@id", SqlDbType.Int).Value = requestId;
                        cmd.ExecuteNonQuery();
                    }

                    tx.Commit();
                    return null;
                }
                catch (Exception ex)
                {
                    try { tx.Rollback(); } catch { }
                    return "Не удалось применить заявку: " + ex.Message;
                }
            }
        }

        public static void Reject(int requestId, string comment)
        {
            using (var conn = Db.Open())
            using (var cmd = new SqlCommand(
                "UPDATE dbo.ChangeRequest SET Status = N'Отклонено', ReviewerName = @rn, " +
                "ReviewedAt = GETDATE(), ReviewComment = @c " +
                "WHERE RequestID = @id AND Status = N'На рассмотрении'", conn))
            {
                cmd.Parameters.AddWithValue("@rn", Session.FullName);
                cmd.Parameters.AddWithValue("@c", comment ?? "");
                cmd.Parameters.Add("@id", SqlDbType.Int).Value = requestId;
                cmd.ExecuteNonQuery();
            }
        }

        // ---------- Применение заявок ----------

        private static string ApplyArchive(SqlConnection conn, SqlTransaction tx, ChangeRequestInfo req)
        {
            if (!req.EntityID.HasValue)
                return "В заявке не указан рейс.";

            int activeTickets;
            using (var cmd = new SqlCommand(
                "SELECT COUNT(*) FROM dbo.Ticket WHERE FlightID = @id AND Status <> N'Возвращён'", conn, tx))
            {
                cmd.Parameters.Add("@id", SqlDbType.Int).Value = req.EntityID.Value;
                activeTickets = (int)cmd.ExecuteScalar();
            }

            if (activeTickets > 0)
                return "Рейс " + req.FlightNumber + " нельзя отправить в архив: по нему есть действующие билеты (" +
                       activeTickets + ", статус отличен от «Возвращён»). Сначала верните или аннулируйте билеты.";

            using (var cmd = new SqlCommand(
                "UPDATE dbo.Flight SET IsArchived = 1 WHERE FlightID = @id", conn, tx))
            {
                cmd.Parameters.Add("@id", SqlDbType.Int).Value = req.EntityID.Value;
                cmd.ExecuteNonQuery();
            }

            LogTx(conn, tx, "Архивирование рейса", "Flight", req.EntityID,
                "Рейс " + req.FlightNumber + " перенесён в архив (заявка #" + req.RequestID + ").");
            return null;
        }

        private static string ApplyFlightChange(SqlConnection conn, SqlTransaction tx, ChangeRequestInfo req)
        {
            string number = (ParseField(req.Payload, "FlightNumber") ?? "").Trim().ToUpperInvariant();
            int airlineId = int.Parse(ParseField(req.Payload, "AirlineID"), Iso);

            var aircraftRaw = ParseField(req.Payload, "AircraftID");
            int? aircraftId = string.IsNullOrEmpty(aircraftRaw) ? (int?)null : int.Parse(aircraftRaw, Iso);

            int depId = int.Parse(ParseField(req.Payload, "DepartureAirportID"), Iso);
            int arrId = int.Parse(ParseField(req.Payload, "ArrivalAirportID"), Iso);
            var dep = ParseDateTime(ParseField(req.Payload, "DepartureTime"));
            var arr = ParseDateTime(ParseField(req.Payload, "ArrivalTime"));
            string status = ParseField(req.Payload, "Status") ?? "По расписанию";
            string gate = ParseField(req.Payload, "GateNumber");

            if (dep == null || arr == null)
                return "В заявке повреждены данные о времени рейса.";
            if (arr <= dep)
                return "Время прилёта должно быть позже времени вылета.";
            if (depId == arrId)
                return "Аэропорт вылета и аэропорт прилёта совпадают.";

            int id = req.EntityID ?? 0;

            // Повторные проверки на момент одобрения: с подачи заявки расписание могло измениться.
            int dup;
            using (var cmd = new SqlCommand(
                "SELECT COUNT(*) FROM dbo.Flight WHERE FlightNumber = @n AND AirlineID = @a " +
                "AND CONVERT(date, DepartureTime) = CONVERT(date, @dt) AND (@id = 0 OR FlightID <> @id)", conn, tx))
            {
                cmd.Parameters.AddWithValue("@n", number);
                cmd.Parameters.Add("@a", SqlDbType.Int).Value = airlineId;
                cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = dep.Value;
                cmd.Parameters.Add("@id", SqlDbType.Int).Value = id;
                dup = (int)cmd.ExecuteScalar();
            }
            if (dup > 0)
                return "Рейс " + number + " этой авиакомпании уже есть в расписании на " +
                       dep.Value.ToString("dd.MM.yyyy") + ".";

            if (aircraftId.HasValue)
            {
                string busy;
                using (var cmd = new SqlCommand(
                    "SELECT TOP 1 FlightNumber FROM dbo.Flight WHERE AircraftID = @ac AND FlightID <> @id " +
                    "AND Status <> N'Отменён' AND DepartureTime < @arr AND @dep < ArrivalTime", conn, tx))
                {
                    cmd.Parameters.Add("@ac", SqlDbType.Int).Value = aircraftId.Value;
                    cmd.Parameters.Add("@id", SqlDbType.Int).Value = id;
                    cmd.Parameters.Add("@arr", SqlDbType.DateTime).Value = arr.Value;
                    cmd.Parameters.Add("@dep", SqlDbType.DateTime).Value = dep.Value;
                    busy = cmd.ExecuteScalar() as string;
                }
                if (busy != null)
                    return "Воздушное судно уже занято рейсом " + busy + ".";
            }

            if (!string.IsNullOrEmpty(gate))
            {
                string busyGate;
                using (var cmd = new SqlCommand(
                    "SELECT TOP 1 FlightNumber FROM dbo.Flight WHERE GateNumber = @g AND FlightID <> @id " +
                    "AND Status <> N'Отменён' AND DepartureTime < @arr AND @dep < ArrivalTime", conn, tx))
                {
                    cmd.Parameters.AddWithValue("@g", gate);
                    cmd.Parameters.Add("@id", SqlDbType.Int).Value = id;
                    cmd.Parameters.Add("@arr", SqlDbType.DateTime).Value = arr.Value;
                    cmd.Parameters.Add("@dep", SqlDbType.DateTime).Value = dep.Value;
                    busyGate = cmd.ExecuteScalar() as string;
                }
                if (busyGate != null)
                    return "Гейт " + gate + " занят рейсом " + busyGate + ".";
            }

            if (req.EntityID.HasValue)
            {
                using (var cmd = new SqlCommand(
                    "UPDATE dbo.Flight SET FlightNumber = @n, AirlineID = @a, AircraftID = @ac, " +
                    "DepartureAirportID = @dp, ArrivalAirportID = @ap, DepartureTime = @dt, ArrivalTime = @at, " +
                    "Status = @st, GateNumber = @g WHERE FlightID = @id", conn, tx))
                {
                    FillFlightParams(cmd, number, airlineId, aircraftId, depId, arrId, dep.Value, arr.Value, status, gate);
                    cmd.Parameters.Add("@id", SqlDbType.Int).Value = req.EntityID.Value;
                    cmd.ExecuteNonQuery();
                }

                LogTx(conn, tx, "Изменение рейса", "Flight", req.EntityID,
                    "Рейс " + number + " изменён по заявке #" + req.RequestID + ": вылет " +
                    dep.Value.ToString("dd.MM.yyyy HH:mm") + ", прилёт " + arr.Value.ToString("dd.MM.yyyy HH:mm") +
                    ", статус «" + status + "»" + (string.IsNullOrEmpty(gate) ? "" : ", гейт " + gate) + ".");
            }
            else
            {
                int newId;
                using (var cmd = new SqlCommand(
                    "INSERT INTO dbo.Flight (FlightNumber, AirlineID, AircraftID, DepartureAirportID, ArrivalAirportID, " +
                    "DepartureTime, ArrivalTime, Status, GateNumber, IsArchived) " +
                    "VALUES (@n, @a, @ac, @dp, @ap, @dt, @at, @st, @g, 0); " +
                    "SELECT CAST(SCOPE_IDENTITY() AS int);", conn, tx))
                {
                    FillFlightParams(cmd, number, airlineId, aircraftId, depId, arrId, dep.Value, arr.Value, status, gate);
                    newId = (int)cmd.ExecuteScalar();
                }

                LogTx(conn, tx, "Создание рейса", "Flight", newId,
                    "Рейс " + number + " создан по заявке #" + req.RequestID + ": вылет " +
                    dep.Value.ToString("dd.MM.yyyy HH:mm") + ", прилёт " + arr.Value.ToString("dd.MM.yyyy HH:mm") +
                    ", статус «" + status + "».");
            }

            return null;
        }

        private static void FillFlightParams(SqlCommand cmd, string number, int airlineId, int? aircraftId,
            int depId, int arrId, DateTime dep, DateTime arr, string status, string gate)
        {
            cmd.Parameters.AddWithValue("@n", number);
            cmd.Parameters.Add("@a", SqlDbType.Int).Value = airlineId;
            var ac = cmd.Parameters.Add("@ac", SqlDbType.Int);
            ac.Value = aircraftId.HasValue ? (object)aircraftId.Value : DBNull.Value;
            cmd.Parameters.Add("@dp", SqlDbType.Int).Value = depId;
            cmd.Parameters.Add("@ap", SqlDbType.Int).Value = arrId;
            cmd.Parameters.Add("@dt", SqlDbType.DateTime).Value = dep;
            cmd.Parameters.Add("@at", SqlDbType.DateTime).Value = arr;
            cmd.Parameters.AddWithValue("@st", status);
            var g = cmd.Parameters.Add("@g", SqlDbType.NVarChar, 10);
            g.Value = string.IsNullOrEmpty(gate) ? (object)DBNull.Value : gate;
        }

        // ---------- Прямые действия администратора ----------

        /// <summary>Администратор архивирует рейс без заявки. null — успех.</summary>
        public static string ArchiveFlightDirect(int flightId, string flightNumber)
        {
            using (var conn = Db.Open())
            {
                int activeTickets;
                using (var cmd = new SqlCommand(
                    "SELECT COUNT(*) FROM dbo.Ticket WHERE FlightID = @id AND Status <> N'Возвращён'", conn))
                {
                    cmd.Parameters.Add("@id", SqlDbType.Int).Value = flightId;
                    activeTickets = (int)cmd.ExecuteScalar();
                }

                if (activeTickets > 0)
                    return "Рейс " + flightNumber + " нельзя отправить в архив: по нему есть действующие билеты.";

                using (var cmd = new SqlCommand(
                    "UPDATE dbo.Flight SET IsArchived = 1 WHERE FlightID = @id", conn))
                {
                    cmd.Parameters.Add("@id", SqlDbType.Int).Value = flightId;
                    cmd.ExecuteNonQuery();
                }

                Log("Архивирование рейса", "Flight", flightId,
                    "Рейс " + flightNumber + " перенесён в архив администратором.");
                return null;
            }
        }

        // ---------- Журнал изменений ----------

        private static void FillLogParams(SqlCommand cmd, string action, string entityType, int? entityId, string details)
        {
            cmd.Parameters.AddWithValue("@u", Session.FullName);
            cmd.Parameters.AddWithValue("@a", action);
            cmd.Parameters.AddWithValue("@et", entityType);
            var eid = cmd.Parameters.Add("@eid", SqlDbType.Int);
            eid.Value = entityId.HasValue ? (object)entityId.Value : DBNull.Value;
            cmd.Parameters.AddWithValue("@d", details ?? "");
        }

        private static void LogTx(SqlConnection conn, SqlTransaction tx, string action, string entityType, int? entityId, string details)
        {
            using (var cmd = new SqlCommand(
                "INSERT INTO dbo.ChangeLog (CreatedAt, PerformedByName, Action, EntityType, EntityID, Details) " +
                "VALUES (GETDATE(), @u, @a, @et, @eid, @d)", conn, tx))
            {
                FillLogParams(cmd, action, entityType, entityId, details);
                cmd.ExecuteNonQuery();
            }
        }

        public static void Log(string action, string entityType, int? entityId, string details)
        {
            using (var conn = Db.Open())
            using (var cmd = new SqlCommand(
                "INSERT INTO dbo.ChangeLog (CreatedAt, PerformedByName, Action, EntityType, EntityID, Details) " +
                "VALUES (GETDATE(), @u, @a, @et, @eid, @d)", conn))
            {
                FillLogParams(cmd, action, entityType, entityId, details);
                cmd.ExecuteNonQuery();
            }
        }

        public static List<LogEntry> GetLog(int limit)
        {
            var entries = new List<LogEntry>();

            using (var conn = Db.Open())
            using (var cmd = new SqlCommand(
                "SELECT TOP (@limit) LogID, CreatedAt, PerformedByName, Action, EntityType, EntityID, Details " +
                "FROM dbo.ChangeLog ORDER BY CreatedAt DESC, LogID DESC", conn))
            {
                cmd.Parameters.AddWithValue("@limit", limit);
                using (var reader = cmd.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        entries.Add(new LogEntry
                        {
                            LogID = reader.GetInt32(0),
                            CreatedAt = reader.GetDateTime(1),
                            PerformedByName = reader.GetString(2),
                            Action = reader.GetString(3),
                            EntityType = reader.GetString(4),
                            EntityID = reader.IsDBNull(5) ? (int?)null : reader.GetInt32(5),
                            Details = reader.GetString(6)
                        });
                    }
                }
            }
            return entries;
        }
    }
}
