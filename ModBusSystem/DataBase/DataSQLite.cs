using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Data.SQLite;
using ModBusSystem.Models;

namespace ModBusSystem.DataBase
{
    /// <summary>
    /// 数据库服务类，负责将历史数据保存到SQLite数据库中，并提供线程安全的数据写入和读取功能。
    /// </summary>
    public class DataSQLite : IDataBaseService
    {
        string Connstr { get; set; } = $"Data Source={AppDomain.CurrentDomain.BaseDirectory}HmiDb.db;Version=3;";
        private readonly object _dblock = new();
        public event Action<string> Log;

        public DataSQLite()
        {
            try//这里触发日志可能控件都没加载出来所以没显示
            {
                using SQLiteConnection conn = new(Connstr);
                conn.Open();
                using var cmd = new SQLiteCommand(
                @"CREATE TABLE IF NOT EXISTS HistoryData(
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TagName TEXT NOT NULL,
                Address INTEGER NOT NULL,
                Value REAL NOT NULL,
                RawValue INTEGER NOT NULL,
                RecordTime TEXT NOT NULL)", conn);
                cmd.ExecuteNonQuery();
                
                ClearData();

            }
            catch (Exception ex)
            {
                Log?.Invoke($"{DateTime.Now:HH:mm:ss.fff}" + "创建失败:" + ex);
            }
        }
        /// <summary>
        /// 定期清理
        /// </summary>
        public void ClearData()
        {
            try
            {
                using SQLiteConnection conn = new(Connstr);
                conn.Open();
                using var cmd = new SQLiteCommand(
                    "DELETE FROM HistoryData WHERE RecordTime < DATEADD(DAY, -30, GETDATE());", conn);
                cmd.ExecuteNonQuery();
            }
            catch (Exception ex)
            {
                Log?.Invoke($"{DateTime.Now:HH:mm:ss.fff}" + "数据库清理失败:" + ex);
            }

        }
        public Task DataWriteAsync(List<HistoryRecord> records)
        {
            return Task.Run(() =>
            {
                if (records == null || records.Count == 0) return;

                try
                {
                    lock (_dblock)
                    {
                        using var conn = new SQLiteConnection(Connstr);
                        conn.Open();
                        using var transaction = conn.BeginTransaction();
                        using var cmd = new SQLiteCommand(
                            "INSERT INTO HistoryData(TagName, Address, Value, RawValue, RecordTime)" +
                            "VALUES(@tag, @addr, @val, @raw, @time)", conn, transaction);
                        var pTag = cmd.Parameters.Add("@tag", System.Data.DbType.String);
                        var pAddr = cmd.Parameters.Add("@addr", System.Data.DbType.Int32);
                        var pVal = cmd.Parameters.Add("@val", System.Data.DbType.Double);
                        var pRaw = cmd.Parameters.Add("@raw", System.Data.DbType.Int32);
                        var pTime = cmd.Parameters.Add("@time", System.Data.DbType.String);

                        string timeStr = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");// 数据库精确到毫秒 不会出现排序错误
                        foreach (var record in records)
                        {
                            pTag.Value = record.TagName;
                            pAddr.Value = record.Address;
                            pVal.Value = Math.Round(record.Value,2);// 保留两位小数
                            pRaw.Value = record.RawValue;
                            pTime.Value = timeStr;
                            cmd.ExecuteNonQuery();
                        }
                        transaction.Commit();
                    }
                }
                catch (Exception ex)
                {
                    Log?.Invoke($"{DateTime.Now:HH:mm:ss.fff}" + "数据库写入失败:" + ex);
                }
            });
        }
        /// <summary>
        /// 读取指定TagName的历史数据，按RecordTime降序排序，最多返回100条记录。
        /// </summary>
        /// <param name="tagName"></param>
        /// <returns></returns>
        public Task<List<HistoryRecord>> DataReadAsync(string tagName)
        {
            return Task.Run(() =>
            {
                var list = new List<HistoryRecord>();
                try
                {
                    lock (_dblock)
                    {
                        using (var conn = new SQLiteConnection(Connstr))
                        {
                            conn.Open();
                            using (var cmd = new SQLiteCommand(
                                "SELECT TagName, Address, Value, RecordTime FROM HistoryData " +
                                "WHERE TagName=@tag ORDER BY RecordTime DESC LIMIT 100", conn))// ASC升序 DESC降序
                            {
                                cmd.Parameters.AddWithValue("@tag", tagName);
                                using (var reader = cmd.ExecuteReader())
                                {
                                    while (reader.Read())
                                    {
                                        var record = new HistoryRecord
                                        {
                                            TagName = reader["TagName"].ToString(),
                                            Address = Convert.ToInt32(reader["Address"]),
                                            Value = Convert.ToDouble(reader["Value"]),
                                            RecordTime = reader["RecordTime"].ToString(),
                                        };
                                        list.Add(record);
                                        Log?.Invoke($"{record.TagName} {record.Value:F2} {record.RecordTime}");
                                    }
                                }
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log?.Invoke($"{DateTime.Now:HH:mm:ss.fff} 数据库读取失败: {ex.Message}");
                }
                return list;
            });
        }
        public void Dispose()
        {
            // pass
        }
    }
}
