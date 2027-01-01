-- When the statistics of this database were last reset. Empty when that never happened.
select stats_reset
from pg_stat_database
where datname = current_database();
