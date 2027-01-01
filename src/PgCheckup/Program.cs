using PgCheckup;

return await App.RunAsync(
    args,
    Environment.GetEnvironmentVariable("PG_CHECKUP_CONNECTION"),
    "pg-checkup-report.html",
    Console.Out,
    Console.Error);
