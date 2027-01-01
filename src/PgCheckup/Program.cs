using PgCheckup;

return await App.RunAsync(
    args,
    Environment.GetEnvironmentVariable("PG_CHECKUP_CONNECTION"),
    Console.Out,
    Console.Error);
