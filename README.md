# pg-checkup

A small command line health check for PostgreSQL. It only reads and never changes the database.
It writes one HTML report that you can open in any browser, also on a phone.

**[Open the sample report](https://steve-nakjevski.github.io/pg-checkup/)**

[![The top of the sample report: 5 problems found, a list of the six checks, and the first slow query with SQL to review](sample/screenshot.png)](https://steve-nakjevski.github.io/pg-checkup/)

The sample comes from the demo database in this repo. All data in it is invented.

It looks for:

- slow queries
- unused indexes
- duplicate indexes
- foreign keys without an index
- tables with many dead rows
- the largest tables and indexes

Each problem comes with the reason it matters and SQL to review before you run it.

The slow query check needs the `pg_stat_statements` extension. Without it, the report says how to turn it on.

## Try it on the demo database

You need Docker and the .NET 11 SDK.

1. Copy `.env.example` to `.env` and set a password in it.
2. Start the demo. It is a small web shop with invented data and problems planted on purpose.

   ```
   docker compose up --wait
   ```

3. Run the checks with the same password.

   ```
   dotnet run --project src/PgCheckup -- "Host=localhost;Port=5433;Database=shop;Username=postgres;Password=..."
   ```

4. Open `pg-checkup-report.html` in a browser. It is in the folder where you ran the command.
   The next run replaces it.

5. Remove the demo when you are done.

   ```
   docker compose down
   ```

The demo keeps its data in memory. Every start gives a fresh copy.
If port 5433 is taken, change `DEMO_PORT` in `.env`.

## Before you share a report

A report can contain private data, such as table names and the text of your queries. Read it first.
