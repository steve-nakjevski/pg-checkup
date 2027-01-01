# pg-checkup

A small command line health check for PostgreSQL. It only reads and never changes the database.

## Try it on the demo database

You need Docker and the .NET 11 SDK.

1. Copy `.env.example` to `.env` and set a password in it.
2. Start the demo. It is a small web shop with invented data and problems planted on purpose.

   ```
   docker compose up --wait
   ```

3. Run the check with the same password.

   ```
   dotnet run --project src/PgCheckup -- "Host=localhost;Port=5433;Database=shop;Username=postgres;Password=..."
   ```

4. Remove the demo when you are done.

   ```
   docker compose down
   ```

The demo keeps its data in memory. Every start gives a fresh copy.
If port 5433 is taken, change `DEMO_PORT` in `.env`.
