-- Tables with at least 1,000 dead rows, and more than one dead row for every five live rows.
-- Autovacuum normally starts at about that share, so more means that it does not keep up.
select
    quote_ident(s.schemaname) || '.' || quote_ident(s.relname)  as table_name,
    to_char(s.n_dead_tup, 'FM999,999,999,999,999')              as dead_rows,
    to_char(s.n_live_tup, 'FM999,999,999,999,990')              as live_rows,
    exists (
        select
        from pg_class t
        cross join lateral pg_options_to_table(t.reloptions) o
        where t.oid = s.relid
          and o.option_name = 'autovacuum_enabled'
          and not o.option_value::boolean
    )                                                           as autovacuum_is_off
from pg_stat_user_tables s
where s.schemaname not like 'pg\_%'   -- skip temporary tables
  and s.n_dead_tup >= 1000
  and s.n_dead_tup > 0.2 * s.n_live_tup
order by s.n_dead_tup desc, table_name;
