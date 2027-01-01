namespace PgCheckup.Checks;

public static class DeadRows
{
    public const string Title = "Tables with many dead rows";

    public static async Task<CheckResult> RunAsync(ReadOnlySession session)
    {
        var findings = await session.QueryAsync(EmbeddedFile.Read("dead_rows.sql"), row =>
        {
            var table = row.GetString(0);
            var deadRows = row.GetString(1);
            var liveRows = row.GetString(2);
            var autovacuumIsOff = row.GetBoolean(3);

            var problem = $"The table has about {deadRows} dead rows and {liveRows} live rows.";
            var sql = $"vacuum (analyze) {table};";
            if (autovacuumIsOff)
            {
                problem += " Autovacuum is off for this table, so nothing cleans them up.";
                sql += $"""

                    -- Turn autovacuum on again, or the dead rows come back.
                    alter table {table} reset (autovacuum_enabled);
                    """;
            }

            return new Finding(
                Subject: table,
                Problem: problem,
                Why: "An update or delete leaves the old row behind until a vacuum cleans it up. "
                    + "Until then it takes disk space, and queries have to read past it.",
                Sql: sql);
        });

        return new CheckResult(Title, Importance.Medium) { Findings = findings };
    }
}
