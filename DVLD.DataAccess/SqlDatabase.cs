using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;

namespace DVLD.DataAccess
{
    public sealed class DatabaseException(string message, int number, Exception inner) : Exception(message, inner)
    {
        public int Number { get; } = number;
    }

    public sealed class SqlDatabase
    {
        private readonly string connectionString;
        private readonly Action<SqlConnection> connectionSetup;

        public SqlDatabase(string connectionString) : this(connectionString, null) { }

        internal SqlDatabase(string connectionString, Action<SqlConnection> connectionSetup)
        {
            this.connectionSetup = connectionSetup;
            try
            {
                var settings = new SqlConnectionStringBuilder(connectionString);
                if (!settings.IntegratedSecurity || string.IsNullOrWhiteSpace(settings.InitialCatalog) ||
                    !string.IsNullOrEmpty(settings.UserID) || !string.IsNullOrEmpty(settings.Password))
                    throw new ArgumentException();
                settings.Encrypt = true;
                settings.PersistSecurityInfo = false;
                settings.ApplicationName = "DVLD";
                // Tests may impersonate a database user on a disposable physical connection.
                if (connectionSetup != null) settings.Pooling = false;
                this.connectionString = settings.ConnectionString;
            }
            catch (ArgumentException)
            {
                throw new DatabaseException("Configure a database name and Windows Authentication in the DVLD connection string.", 0, null);
            }
        }

        public T Read<T>(Func<SqlRepository, T> operation) => Run(operation, false);
        public T Write<T>(Func<SqlRepository, T> operation) => Run(operation, true);

        private T Run<T>(Func<SqlRepository,T> operation, bool transactional)
        {
            try
            {
                using var connection = new SqlConnection(connectionString);
                connection.Open();
                connectionSetup?.Invoke(connection);
                using (var settings = connection.CreateCommand())
                {
                    settings.CommandText = """
                        SET ANSI_NULLS ON;
                        SET ANSI_PADDING ON;
                        SET ANSI_WARNINGS ON;
                        SET ARITHABORT ON;
                        SET CONCAT_NULL_YIELDS_NULL ON;
                        SET QUOTED_IDENTIFIER ON;
                        SET NUMERIC_ROUNDABORT OFF;
                        SET XACT_ABORT ON;
                        """;
                    settings.ExecuteNonQuery();
                }

                using var transaction = transactional ? connection.BeginTransaction(IsolationLevel.ReadCommitted) : null;
                T result = operation(new SqlRepository(connection, transaction));
                transaction?.Commit();
                return result;
            }
            catch (SqlException error)
            {
                int number = error.Errors.Cast<SqlError>().FirstOrDefault(e => e.Number is >= 51101 and <= 51112)?.Number ?? error.Number;
                string message = error.Errors.Cast<SqlError>().FirstOrDefault(e => e.Number == number)?.Message ?? error.Message;
                throw new DatabaseException(message, number, error);
            }
        }
    }

    public sealed class Row
    {
        private readonly Dictionary<string, object> values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        internal Row(SqlDataReader reader)
        {
            for (int index = 0; index < reader.FieldCount; index++)
                values.Add(reader.GetName(index), reader.IsDBNull(index) ? null : reader.GetValue(index));
        }

        public T Get<T>(string name)
        {
            object value = values[name];
            if (value == null)
                return default;
            if (value is T exact)
                return exact;
            return (T)Convert.ChangeType(value, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
        }
    }

    public sealed partial class SqlRepository
    {
        private readonly SqlConnection connection;
        private readonly SqlTransaction transaction;

        internal SqlRepository(SqlConnection connection, SqlTransaction transaction)
        {
            this.connection = connection;
            this.transaction = transaction;
        }

        private SqlCommand Command(string sql, SqlParameter[] parameters)
        {
            var command = new SqlCommand(sql, connection, transaction) { CommandTimeout = 15 };
            command.Parameters.AddRange(parameters);
            return command;
        }

        private List<Row> Query(string sql, params SqlParameter[] parameters)
        {
            using var command = Command(sql, parameters);
            using var reader = command.ExecuteReader();
            var result = new List<Row>();
            while (reader.Read())
                result.Add(new Row(reader));
            return result;
        }

        private Row One(string sql, params SqlParameter[] parameters) => Query(sql, parameters).SingleOrDefault();

        private void Execute(string sql, params SqlParameter[] parameters)
        {
            using var command = Command(sql, parameters);
            command.ExecuteNonQuery();
        }

        private int Identity(string sql, params SqlParameter[] parameters) =>
            One(sql + "\nSELECT CONVERT(int,SCOPE_IDENTITY()) AS Id;", parameters).Get<int>("Id");

        private static SqlParameter P(string name, SqlDbType type, object value, int size = 0) =>
            new SqlParameter("@" + name, type, size) { Value = value ?? DBNull.Value };
        private static SqlParameter Id(string name, int? value) => P(name, SqlDbType.Int, value);
        private static SqlParameter Small(string name, int value) => P(name, SqlDbType.SmallInt, (short)value);
        private static SqlParameter Tiny(string name, int? value) => P(name, SqlDbType.TinyInt, value.HasValue ? (byte?)value.Value : null);
        private static SqlParameter N(string name, string value, int size) => P(name, SqlDbType.NVarChar, value, size);
        private static SqlParameter V(string name, string value, int size) => P(name, SqlDbType.VarChar, value, size);
        private static SqlParameter Code(string name, string value, int size) => P(name, SqlDbType.Char, value, size);
        private static SqlParameter Day(string name, DateTime value) => P(name, SqlDbType.Date, value.Date);
        private static SqlParameter Time(string name, DateTime value) => new SqlParameter("@" + name, SqlDbType.DateTime2) { Scale = 3, Value = value };
        private static SqlParameter Bit(string name, bool value) => P(name, SqlDbType.Bit, value);
        private static SqlParameter Amount(string name, decimal value) => new SqlParameter("@" + name, SqlDbType.Decimal) { Precision = 12, Scale = 3, Value = value };
        private static SqlParameter Bytes(string name, byte[] value, int size) => P(name, SqlDbType.VarBinary, value, size);
    }
}
