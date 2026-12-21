using System.Globalization;
using Microsoft.Data.Sqlite;

namespace InputTracker.Storage;

internal static class StorageQuery
{
    public static DateOnly? FirstRecordedDate(SqliteConnection connection, string timeZoneId)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT MIN(first_date) FROM (
                SELECT MIN(capture_local_date) AS first_date FROM keyboard_daily WHERE time_zone_id = $zone
                UNION ALL
                SELECT MIN(capture_local_date) FROM mouse_button_daily WHERE time_zone_id = $zone
                UNION ALL
                SELECT MIN(capture_local_date) FROM mouse_activity_daily WHERE time_zone_id = $zone
                UNION ALL
                SELECT MIN(capture_local_date) FROM gamepad_daily WHERE time_zone_id = $zone
            );
            """;
        command.Parameters.AddWithValue("$zone", timeZoneId);
        return command.ExecuteScalar() is string date
            ? DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null;
    }

    public static StorageKeyboardPeriodResult QueryKeyboardPeriod(
        SqliteConnection connection,
        StoragePeriodKind kind,
        DateOnly containingDate,
        string timeZoneId,
        Guid? deviceId)
    {
        StorageResolvedPeriod period = StoragePeriodResolver.Resolve(kind, containingDate, timeZoneId);
        return QueryKeyboardResolved(connection, period, deviceId);
    }

    public static StorageKeyboardPeriodResult QueryKeyboardRange(
        SqliteConnection connection,
        DateOnly inclusiveStartDate,
        DateOnly inclusiveEndDate,
        string timeZoneId,
        Guid? deviceId)
    {
        StorageResolvedPeriod period = StoragePeriodResolver.ResolveRange(
            inclusiveStartDate, inclusiveEndDate, timeZoneId);
        return QueryKeyboardResolved(connection, period, deviceId);
    }

    private static StorageKeyboardPeriodResult QueryKeyboardResolved(
        SqliteConnection connection,
        StorageResolvedPeriod period,
        Guid? deviceId)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (deviceId == Guid.Empty)
        {
            throw new ArgumentException("A device filter must be non-empty when supplied.", nameof(deviceId));
        }

        if (deviceId is Guid requested)
        {
            EnsureDeviceKind(connection, requested, StorageDeviceKind.Keyboard);
        }

        IReadOnlyList<string> zones = ReadCaptureTimeZones(connection, deviceId);
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT k.device_id, k.make_code, k.is_e0, k.is_e1,
                   SUM(k.press_count), SUM(k.hold_duration_us)
            FROM keyboard_daily k
            JOIN devices d ON d.device_id = k.device_id
            WHERE d.kind = $keyboard
              AND k.time_zone_id = $zone
              AND k.capture_local_date >= $start
              AND k.capture_local_date < $end
              AND ($device IS NULL OR k.device_id = $device)
            GROUP BY k.device_id, k.make_code, k.is_e0, k.is_e1
            ORDER BY k.device_id, k.make_code, k.is_e0, k.is_e1;
            """;
        command.Parameters.AddWithValue("$keyboard", (int)StorageDeviceKind.Keyboard);
        command.Parameters.AddWithValue("$zone", period.TimeZoneId);
        command.Parameters.AddWithValue("$start", FormatDate(period.LocalStartDate));
        command.Parameters.AddWithValue("$end", FormatDate(period.LocalEndDate));
        command.Parameters.AddWithValue("$device", deviceId is Guid value
            ? value.ToString("N")
            : DBNull.Value);

        using SqliteDataReader reader = command.ExecuteReader();
        var rows = new List<StorageKeyboardPeriodAggregate>();
        while (reader.Read())
        {
            if (!Guid.TryParseExact(reader.GetString(0), "N", out Guid rowDevice)
                || rowDevice == Guid.Empty
                || reader.GetInt64(1) is < 0 or > ushort.MaxValue)
            {
                throw new InvalidDataException("A keyboard aggregate identity is invalid.");
            }

            long isE0 = reader.GetInt64(2);
            long isE1 = reader.GetInt64(3);
            long presses = reader.GetInt64(4);
            long duration = reader.GetInt64(5);
            if ((isE0 != 0 && isE0 != 1)
                || (isE1 != 0 && isE1 != 1)
                || (isE0 == 1 && isE1 == 1)
                || presses < 0
                || duration < 0)
            {
                throw new InvalidDataException("A keyboard aggregate value is invalid.");
            }

            rows.Add(new StorageKeyboardPeriodAggregate(
                rowDevice,
                checked((ushort)reader.GetInt64(1)),
                isE0 == 1,
                isE1 == 1,
                presses,
                duration));
        }

        return new StorageKeyboardPeriodResult(period, rows, zones);
    }

    public static StorageMouseButtonPeriodResult QueryMouseButtonsPeriod(
        SqliteConnection connection,
        StoragePeriodKind kind,
        DateOnly containingDate,
        string timeZoneId,
        Guid? deviceId)
    {
        StorageResolvedPeriod period = StoragePeriodResolver.Resolve(kind, containingDate, timeZoneId);
        return QueryMouseButtonsResolved(connection, period, deviceId);
    }

    public static StorageMouseButtonPeriodResult QueryMouseButtonsRange(
        SqliteConnection connection,
        DateOnly inclusiveStartDate,
        DateOnly inclusiveEndDate,
        string timeZoneId,
        Guid? deviceId)
    {
        StorageResolvedPeriod period = StoragePeriodResolver.ResolveRange(
            inclusiveStartDate, inclusiveEndDate, timeZoneId);
        return QueryMouseButtonsResolved(connection, period, deviceId);
    }

    public static StorageGamepadButtonPeriodResult QueryGamepadButtonsPeriod(
        SqliteConnection connection,
        StoragePeriodKind kind,
        DateOnly containingDate,
        string timeZoneId,
        Guid? deviceId)
    {
        StorageResolvedPeriod period = StoragePeriodResolver.Resolve(kind, containingDate, timeZoneId);
        return QueryGamepadResolved(connection, period, deviceId);
    }

    public static StorageGamepadButtonPeriodResult QueryGamepadButtonsRange(
        SqliteConnection connection,
        DateOnly inclusiveStartDate,
        DateOnly inclusiveEndDate,
        string timeZoneId,
        Guid? deviceId)
    {
        StorageResolvedPeriod period = StoragePeriodResolver.ResolveRange(
            inclusiveStartDate, inclusiveEndDate, timeZoneId);
        return QueryGamepadResolved(connection, period, deviceId);
    }

    private static StorageGamepadButtonPeriodResult QueryGamepadResolved(
        SqliteConnection connection,
        StorageResolvedPeriod period,
        Guid? deviceId)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (deviceId == Guid.Empty)
            throw new ArgumentException("A device filter must be non-empty when supplied.", nameof(deviceId));
        if (deviceId is Guid requested)
            EnsureDeviceKind(connection, requested, StorageDeviceKind.Gamepad);

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT g.device_id, g.configuration_revision, g.button, SUM(g.press_count), g.direction, SUM(g.duration_us)
            FROM gamepad_daily g
            WHERE g.time_zone_id = $zone
              AND g.capture_local_date >= $start AND g.capture_local_date < $end
              AND ($device IS NULL OR g.device_id = $device)
            GROUP BY g.device_id, g.configuration_revision, g.button, g.direction
            ORDER BY g.device_id, g.configuration_revision, g.button, g.direction;
            """;
        command.Parameters.AddWithValue("$zone", period.TimeZoneId);
        command.Parameters.AddWithValue("$start", FormatDate(period.LocalStartDate));
        command.Parameters.AddWithValue("$end", FormatDate(period.LocalEndDate));
        command.Parameters.AddWithValue("$device", deviceId is Guid value ? value.ToString("N") : DBNull.Value);
        using SqliteDataReader reader = command.ExecuteReader();
        var rows = new List<StorageGamepadButtonPeriodAggregate>();
        while (reader.Read())
        {
            long rawButton = reader.GetInt64(2);
            long count = reader.GetInt64(3);
            if (!Guid.TryParseExact(reader.GetString(0), "N", out Guid rowDevice)
                || rowDevice == Guid.Empty || reader.GetInt64(1) <= 0
                || rawButton is < 0 or > 15 || count < 0 || reader.GetInt64(4) is < -1 or > 7)
                throw new InvalidDataException("A gamepad aggregate is invalid.");
            rows.Add(new StorageGamepadButtonPeriodAggregate(
                rowDevice, checked((int)reader.GetInt64(1)), (StorageGamepadButton)rawButton, count, reader.GetInt32(4), reader.GetInt64(5)));
        }

        using SqliteCommand zonesCommand = connection.CreateCommand();
        zonesCommand.CommandText = """
            SELECT DISTINCT time_zone_id FROM gamepad_daily
            WHERE ($device IS NULL OR device_id = $device) ORDER BY time_zone_id;
            """;
        zonesCommand.Parameters.AddWithValue("$device", deviceId is Guid zoneDevice ? zoneDevice.ToString("N") : DBNull.Value);
        using SqliteDataReader zonesReader = zonesCommand.ExecuteReader();
        var zones = new List<string>();
        while (zonesReader.Read())
        {
            string zone = zonesReader.GetString(0);
            _ = StoragePeriodResolver.Resolve(StoragePeriodKind.Day, new DateOnly(2000, 1, 1), zone);
            zones.Add(zone);
        }
        return new StorageGamepadButtonPeriodResult(period, rows, zones);
    }

    private static StorageMouseButtonPeriodResult QueryMouseButtonsResolved(
        SqliteConnection connection,
        StorageResolvedPeriod period,
        Guid? deviceId)
    {
        ArgumentNullException.ThrowIfNull(connection);
        if (deviceId == Guid.Empty)
        {
            throw new ArgumentException("A device filter must be non-empty when supplied.", nameof(deviceId));
        }

        if (deviceId is Guid requested)
        {
            EnsureDeviceKind(connection, requested, StorageDeviceKind.Mouse);
        }

        IReadOnlyList<string> zones = ReadMouseButtonCaptureTimeZones(connection, deviceId);
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT m.device_id, m.button, SUM(m.press_count)
            FROM mouse_button_daily m
            JOIN devices d ON d.device_id = m.device_id
            WHERE d.kind = $mouse
              AND m.time_zone_id = $zone
              AND m.capture_local_date >= $start
              AND m.capture_local_date < $end
              AND ($device IS NULL OR m.device_id = $device)
            GROUP BY m.device_id, m.button
            ORDER BY m.device_id, m.button;
            """;
        command.Parameters.AddWithValue("$mouse", (int)StorageDeviceKind.Mouse);
        command.Parameters.AddWithValue("$zone", period.TimeZoneId);
        command.Parameters.AddWithValue("$start", FormatDate(period.LocalStartDate));
        command.Parameters.AddWithValue("$end", FormatDate(period.LocalEndDate));
        command.Parameters.AddWithValue("$device", deviceId is Guid value
            ? value.ToString("N")
            : DBNull.Value);

        using SqliteDataReader reader = command.ExecuteReader();
        var rows = new List<StorageMouseButtonPeriodAggregate>();
        while (reader.Read())
        {
            long button = reader.GetInt64(1);
            long presses = reader.GetInt64(2);
            if (!Guid.TryParseExact(reader.GetString(0), "N", out Guid rowDevice)
                || rowDevice == Guid.Empty
                || button is < (long)StorageMouseButton.Left or > (long)StorageMouseButton.X2
                || presses <= 0)
            {
                throw new InvalidDataException("A mouse button aggregate is invalid.");
            }

            rows.Add(new StorageMouseButtonPeriodAggregate(
                rowDevice,
                (StorageMouseButton)button,
                presses));
        }

        reader.Close();
        command.CommandText = """
            SELECT m.device_id, m.metric, SUM(m.amount)
            FROM mouse_activity_daily m
            JOIN devices d ON d.device_id = m.device_id
            WHERE d.kind = $mouse AND m.time_zone_id = $zone
              AND m.capture_local_date >= $start AND m.capture_local_date < $end
              AND ($device IS NULL OR m.device_id = $device)
            GROUP BY m.device_id, m.metric
            ORDER BY m.device_id, m.metric;
            """;
        using var activityReader = command.ExecuteReader();
        var activity = new List<StorageMouseActivity>();
        while (activityReader.Read())
            activity.Add(new(Guid.ParseExact(activityReader.GetString(0), "N"),
                (StorageMouseMetric)activityReader.GetInt32(1), activityReader.GetInt64(2)));
        return new StorageMouseButtonPeriodResult(period, rows, zones) { Activity = activity };
    }

    private static IReadOnlyList<string> ReadCaptureTimeZones(
        SqliteConnection connection,
        Guid? deviceId)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT DISTINCT k.time_zone_id
            FROM keyboard_daily k
            JOIN devices d ON d.device_id = k.device_id
            WHERE d.kind = $keyboard
              AND ($device IS NULL OR k.device_id = $device)
            ORDER BY k.time_zone_id;
            """;
        command.Parameters.AddWithValue("$keyboard", (int)StorageDeviceKind.Keyboard);
        command.Parameters.AddWithValue("$device", deviceId is Guid value
            ? value.ToString("N")
            : DBNull.Value);
        using SqliteDataReader reader = command.ExecuteReader();
        var result = new List<string>();
        while (reader.Read())
        {
            string zone = reader.GetString(0);
            _ = StoragePeriodResolver.Resolve(StoragePeriodKind.Day, new DateOnly(2000, 1, 1), zone);
            result.Add(zone);
        }

        return result;
    }

    private static IReadOnlyList<string> ReadMouseButtonCaptureTimeZones(
        SqliteConnection connection,
        Guid? deviceId)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            SELECT DISTINCT m.time_zone_id
            FROM (
                SELECT device_id, time_zone_id FROM mouse_button_daily
                UNION ALL
                SELECT device_id, time_zone_id FROM mouse_activity_daily
            ) m
            JOIN devices d ON d.device_id = m.device_id
            WHERE d.kind = $mouse
              AND ($device IS NULL OR m.device_id = $device)
            ORDER BY m.time_zone_id;
            """;
        command.Parameters.AddWithValue("$mouse", (int)StorageDeviceKind.Mouse);
        command.Parameters.AddWithValue("$device", deviceId is Guid value
            ? value.ToString("N")
            : DBNull.Value);
        using SqliteDataReader reader = command.ExecuteReader();
        var result = new List<string>();
        while (reader.Read())
        {
            string zone = reader.GetString(0);
            _ = StoragePeriodResolver.Resolve(StoragePeriodKind.Day, new DateOnly(2000, 1, 1), zone);
            result.Add(zone);
        }

        return result;
    }

    private static void EnsureDeviceKind(
        SqliteConnection connection,
        Guid deviceId,
        StorageDeviceKind expected)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT kind FROM devices WHERE device_id = $device;";
        command.Parameters.AddWithValue("$device", deviceId.ToString("N"));
        object? value = command.ExecuteScalar();
        if (value is not long kind || kind != (long)expected)
        {
            throw new InvalidDataException("The requested device is missing or has the wrong kind.");
        }
    }

    private static string FormatDate(DateOnly value) =>
        value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
