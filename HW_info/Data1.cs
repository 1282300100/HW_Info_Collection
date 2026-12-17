using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SQLite;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace HW_info
{
    public enum SubmitStatus
    {
        NewDevice,
        Updated,
        OwnerChanged,
        Rebound
    }

    public sealed class SubmitResult
    {
        public string Status { get; set; }
        public string CurrentOwner { get; set; }
        public string NewOwner { get; set; }
        public string Message { get; set; }
    }

    public sealed class SubmitRequest
    {
        public MyData Data { get; set; }
        public bool ConfirmOwnerChange { get; set; }
    }

    public sealed class DisplayAsset
    {
        public string 显示器编码后四位 { get; set; }
        public string 使用人 { get; set; }
        public string 位置 { get; set; }
        public string 备注 { get; set; }
        public DateTime 创建时间 { get; set; }
        public DateTime 更新时间 { get; set; }
    }

    public static class Data1
    {
        static readonly object obj = new object();
        static readonly string databaseFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "HW_info.db");
        static readonly string legacyFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "HW_info_Datas.xml");
        static readonly string backupFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "HW_info_Datas.xml.migrated");
        static readonly string connectionString = "Data Source=" + databaseFile + ";Version=3;foreign keys=True;";

        static Data1()
        {
            lock (obj)
            {
                Initialize();
            }
        }

        public static IEnumerable<MyData> Datas => Query("SELECT DataXml FROM Devices ORDER BY LastSeen");
        public static int Count => Query("SELECT DataXml FROM Devices").Count;
        public static IEnumerable<MyData> Distinct => Datas;
        public static IEnumerable<MyData> Latest => Query("SELECT DataXml FROM Devices ORDER BY LastSeen DESC");
        public static IEnumerable<DisplayAsset> Displays => QueryDisplays();

        public static SubmitResult Submit(MyData data, bool confirmOwnerChange)
        {
            if (data == null) return null;
            var key = DeviceKey(data.MAC地址, data);
            lock (obj)
            {
                using (var connection = Open())
                using (var transaction = connection.BeginTransaction())
                {
                    var existing = Find(connection, transaction, key);
                    if (existing == null)
                    {
                        SaveDevice(connection, transaction, key, data, DateTime.Now, DateTime.Now);
                        transaction.Commit();
                        return new SubmitResult { Status = SubmitStatus.NewDevice.ToString(), NewOwner = data.姓名, Message = "已登记新设备。" };
                    }

                    if (!string.Equals(existing.姓名 ?? string.Empty, data.姓名 ?? string.Empty, StringComparison.OrdinalIgnoreCase) && !confirmOwnerChange)
                    {
                        transaction.Rollback();
                        return new SubmitResult { Status = SubmitStatus.OwnerChanged.ToString(), CurrentOwner = existing.姓名, NewOwner = data.姓名, Message = "设备使用人发生变化，需要确认改绑。" };
                    }

                    var status = string.Equals(existing.姓名 ?? string.Empty, data.姓名 ?? string.Empty, StringComparison.OrdinalIgnoreCase)
                        ? SubmitStatus.Updated : SubmitStatus.Rebound;
                    var now = DateTime.Now;
                    SaveDevice(connection, transaction, key, data, existing.首次提交时间, now);
                    if (status == SubmitStatus.Rebound)
                    {
                        using (var command = connection.CreateCommand())
                        {
                            command.Transaction = transaction;
                            command.CommandText = "INSERT INTO AssignmentHistory(DeviceKey, OldOwner, NewOwner, OldLocation, NewLocation, ChangedAt) VALUES(@key,@old,@new,@oldLocation,@newLocation,@at)";
                            Add(command, "@key", key);
                            Add(command, "@old", existing.姓名);
                            Add(command, "@new", data.姓名);
                            Add(command, "@oldLocation", existing.位置);
                            Add(command, "@newLocation", data.位置);
                            Add(command, "@at", now.ToString("o"));
                            command.ExecuteNonQuery();
                        }
                    }
                    transaction.Commit();
                    return new SubmitResult { Status = status.ToString(), CurrentOwner = existing.姓名, NewOwner = data.姓名, Message = status == SubmitStatus.Rebound ? "设备已完成换人绑定。" : "设备信息已更新。" };
                }
            }
        }

        public static bool Update(MyData original, MyData updated)
        {
            if (original == null || updated == null) return false;
            var key = DeviceKey(original.MAC地址, original);
            lock (obj)
            {
                using (var connection = Open())
                using (var transaction = connection.BeginTransaction())
                {
                    var existing = Find(connection, transaction, key);
                    if (existing == null) return false;
                    var now = DateTime.Now;
                    SaveDevice(connection, transaction, key, updated, existing.首次提交时间, now);
                    if (!string.Equals(existing.姓名 ?? string.Empty, updated.姓名 ?? string.Empty, StringComparison.OrdinalIgnoreCase))
                    {
                        using (var command = connection.CreateCommand())
                        {
                            command.Transaction = transaction;
                            command.CommandText = "INSERT INTO AssignmentHistory(DeviceKey, OldOwner, NewOwner, OldLocation, NewLocation, ChangedAt) VALUES(@key,@old,@new,@oldLocation,@newLocation,@at)";
                            Add(command, "@key", key); Add(command, "@old", existing.姓名); Add(command, "@new", updated.姓名);
                            Add(command, "@oldLocation", existing.位置); Add(command, "@newLocation", updated.位置); Add(command, "@at", now.ToString("o"));
                            command.ExecuteNonQuery();
                        }
                    }
                    transaction.Commit();
                    return true;
                }
            }
        }

        public static bool Delete(MyData target)
        {
            if (target == null) return false;
            lock (obj)
            {
                using (var connection = Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "DELETE FROM Devices WHERE DeviceKey=@key";
                    Add(command, "@key", DeviceKey(target.MAC地址, target));
                    return command.ExecuteNonQuery() > 0;
                }
            }
        }

        public static DisplayAsset SaveDisplay(DisplayAsset asset)
        {
            if (asset == null) return null;
            var code = (asset.显示器编码后四位 ?? string.Empty).Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(code)) throw new ArgumentException("显示器编码后四位不能为空。");
            var owner = (asset.使用人 ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(owner)) throw new ArgumentException("使用人不能为空。");
            lock (obj)
            {
                using (var connection = Open())
                using (var transaction = connection.BeginTransaction())
                {
                    var now = DateTime.Now;
                    var createdAt = now;
                    using (var lookup = connection.CreateCommand())
                    {
                        lookup.Transaction = transaction;
                        lookup.CommandText = "SELECT CreatedAt FROM Displays WHERE DisplayCode=@code";
                        Add(lookup, "@code", code);
                        var existing = lookup.ExecuteScalar();
                        if (existing != null && existing != DBNull.Value)
                        {
                            DateTime parsed;
                            if (DateTime.TryParse(Convert.ToString(existing), out parsed)) createdAt = parsed;
                        }
                    }
                    using (var command = connection.CreateCommand())
                    {
                        command.Transaction = transaction;
                        command.CommandText = "INSERT INTO Displays(DisplayCode,Owner,Location,Note,CreatedAt,UpdatedAt) VALUES(@code,@owner,@location,@note,@created,@updated) ON CONFLICT(DisplayCode) DO UPDATE SET Owner=@owner,Location=@location,Note=@note,UpdatedAt=@updated";
                        Add(command, "@code", code);
                        Add(command, "@owner", owner);
                        Add(command, "@location", (asset.位置 ?? string.Empty).Trim());
                        Add(command, "@note", (asset.备注 ?? string.Empty).Trim());
                        Add(command, "@created", createdAt.ToString("o"));
                        Add(command, "@updated", now.ToString("o"));
                        command.ExecuteNonQuery();
                    }
                    transaction.Commit();
                    return new DisplayAsset
                    {
                        显示器编码后四位 = code,
                        使用人 = owner,
                        位置 = (asset.位置 ?? string.Empty).Trim(),
                        备注 = (asset.备注 ?? string.Empty).Trim(),
                        创建时间 = createdAt,
                        更新时间 = now
                    };
                }
            }
        }

        public static bool DeleteDisplay(DisplayAsset asset)
        {
            if (asset == null) return false;
            var code = (asset.显示器编码后四位 ?? string.Empty).Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(code)) return false;
            lock (obj)
            {
                using (var connection = Open())
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "DELETE FROM Displays WHERE DisplayCode=@code";
                    Add(command, "@code", code);
                    return command.ExecuteNonQuery() > 0;
                }
            }
        }

        static List<DisplayAsset> QueryDisplays()
        {
            var result = new List<DisplayAsset>();
            lock (obj)
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT DisplayCode,Owner,Location,Note,CreatedAt,UpdatedAt FROM Displays ORDER BY UpdatedAt DESC, DisplayCode";
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        DateTime created;
                        DateTime updated;
                        DateTime.TryParse(reader.GetString(4), out created);
                        DateTime.TryParse(reader.GetString(5), out updated);
                        result.Add(new DisplayAsset
                        {
                            显示器编码后四位 = reader.IsDBNull(0) ? string.Empty : reader.GetString(0),
                            使用人 = reader.IsDBNull(1) ? string.Empty : reader.GetString(1),
                            位置 = reader.IsDBNull(2) ? string.Empty : reader.GetString(2),
                            备注 = reader.IsDBNull(3) ? string.Empty : reader.GetString(3),
                            创建时间 = created,
                            更新时间 = updated
                        });
                    }
                }
            }
            return result;
        }

        static void Initialize()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(databaseFile));
            using (var connection = Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "CREATE TABLE IF NOT EXISTS Devices(DeviceKey TEXT PRIMARY KEY, MacAddress TEXT NOT NULL, CurrentOwner TEXT, DataXml TEXT NOT NULL, FirstSeen TEXT NOT NULL, LastSeen TEXT NOT NULL); CREATE TABLE IF NOT EXISTS AssignmentHistory(Id INTEGER PRIMARY KEY AUTOINCREMENT, DeviceKey TEXT NOT NULL, OldOwner TEXT, NewOwner TEXT, OldLocation TEXT, NewLocation TEXT, ChangedAt TEXT NOT NULL); CREATE TABLE IF NOT EXISTS Displays(DisplayCode TEXT PRIMARY KEY, Owner TEXT NOT NULL, Location TEXT, Note TEXT, CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL);";
                command.ExecuteNonQuery();
            }
            if (File.Exists(legacyFile) && !File.Exists(backupFile) && !HasDevices())
            {
                var legacy = XmlConvert.Deserialize<List<MyData>>(File.ReadAllText(legacyFile, Encoding.UTF8)) ?? new List<MyData>();
                foreach (var item in legacy) Submit(item, true);
                File.Copy(legacyFile, backupFile, true);
            }
        }

        static bool HasDevices()
        {
            using (var connection = Open()) using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT COUNT(*) FROM Devices";
                return Convert.ToInt32(command.ExecuteScalar()) > 0;
            }
        }

        static SQLiteConnection Open()
        {
            var connection = new SQLiteConnection(connectionString);
            connection.Open();
            return connection;
        }

        static List<MyData> Query(string sql)
        {
            var result = new List<MyData>();
            lock (obj)
            using (var connection = Open()) using (var command = connection.CreateCommand())
            {
                command.CommandText = sql;
                using (var reader = command.ExecuteReader())
                while (reader.Read())
                {
                    var item = XmlConvert.Deserialize<MyData>(reader.GetString(0));
                    if (item != null) result.Add(item);
                }
            }
            return result;
        }

        static DeviceSnapshot Find(SQLiteConnection connection, SQLiteTransaction transaction, string key)
        {
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "SELECT DataXml, FirstSeen FROM Devices WHERE DeviceKey=@key";
                Add(command, "@key", key);
                using (var reader = command.ExecuteReader())
                {
                    if (!reader.Read()) return null;
                    return new DeviceSnapshot
                    {
                        Data = XmlConvert.Deserialize<MyData>(reader.GetString(0)),
                        首次提交时间 = DateTime.Parse(reader.GetString(1))
                    };
                }
            }
        }

        static void SaveDevice(SQLiteConnection connection, SQLiteTransaction transaction, string key, MyData data, DateTime firstSeen, DateTime lastSeen)
        {
            data.提交时间 = lastSeen;
            using (var command = connection.CreateCommand())
            {
                command.Transaction = transaction;
                command.CommandText = "INSERT INTO Devices(DeviceKey,MacAddress,CurrentOwner,DataXml,FirstSeen,LastSeen) VALUES(@key,@mac,@owner,@xml,@first,@last) ON CONFLICT(DeviceKey) DO UPDATE SET MacAddress=@mac,CurrentOwner=@owner,DataXml=@xml,LastSeen=@last";
                Add(command, "@key", key); Add(command, "@mac", data.MAC地址); Add(command, "@owner", data.姓名); Add(command, "@xml", data.ToXml());
                Add(command, "@first", firstSeen.ToString("o")); Add(command, "@last", lastSeen.ToString("o"));
                command.ExecuteNonQuery();
            }
        }

        static string DeviceKey(string mac, MyData data)
        {
            var value = (mac ?? string.Empty).Trim().ToUpperInvariant();
            if (!string.IsNullOrWhiteSpace(value)) return value;
            var legacySource = "legacy:" + (data?.计算机名 ?? string.Empty) + "|" + (data?.序列号 ?? string.Empty);
            using (var sha = SHA256.Create())
            {
                var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(legacySource));
                return "legacy-" + BitConverter.ToString(bytes).Replace("-", string.Empty).Substring(0, 16);
            }
        }

        static void Add(SQLiteCommand command, string name, object value) { command.Parameters.AddWithValue(name, value ?? DBNull.Value); }

        sealed class DeviceSnapshot
        {
            public MyData Data { get; set; }
            public DateTime 首次提交时间 { get; set; }
            public string 姓名 => Data == null ? null : Data.姓名;
            public string 位置 => Data == null ? null : Data.位置;
        }

        public static string ToCsv(IEnumerable<MyData> datas) { return ConvertListToCsv(datas); }
        static string ConvertListToCsv<T>(IEnumerable<T> list, bool includeHeader = true)
        {
            if (list == null) return string.Empty;
            var sb = new StringBuilder(); var properties = typeof(T).GetProperties();
            if (includeHeader) sb.AppendLine(string.Join(",", properties.Select(p => CsvEscape(p.Name))));
            foreach (var item in list) sb.AppendLine(string.Join(",", properties.Select(p => CsvEscape(p.GetValue(item)))));
            return sb.ToString();
        }
        static string CsvEscape(object value) { var text = Convert.ToString(value) ?? string.Empty; return "\"" + text.Replace("\"", "\"\"") + "\""; }
        public static string ToHtml(IEnumerable<MyData> datas)
        {
            var dt = new DataTable(typeof(MyData).Name); var properties = typeof(MyData).GetProperties();
            foreach (var prop in properties) dt.Columns.Add(prop.Name, Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType);
            foreach (var item in datas) { var row = dt.NewRow(); foreach (var prop in properties) row[prop.Name] = prop.GetValue(item) ?? DBNull.Value; dt.Rows.Add(row); }
            var sb = new StringBuilder("<html><head><meta http-equiv='content-type' content='text/html; charset=utf-8'></head><body><table border='1'><tr><th>序号</th>");
            foreach (DataColumn column in dt.Columns) sb.Append("<th>").Append(column.ColumnName).Append("</th>"); sb.Append("</tr>");
            for (int i = 0; i < dt.Rows.Count; i++) { sb.Append("<tr><td>").Append(i + 1).Append("</td>"); foreach (DataColumn column in dt.Columns) sb.Append("<td>").Append(System.Net.WebUtility.HtmlEncode(Convert.ToString(dt.Rows[i][column]))).Append("</td>"); sb.Append("</tr>"); }
            return sb.Append("</table></body></html>").ToString();
        }
    }
}
