-- Indexes that no query used since the statistics were last reset.
--
-- Left out:
--   * indexes that enforce a rule: primary keys, unique indexes and exclusion constraints
--   * indexes with an identical twin. Only the duplicate check reports those. If both checks
--     did, one could suggest dropping the first index and the other one the second.
--     Keep the comparison the same as in duplicate_indexes.sql.
select
    quote_ident(n.nspname) || '.' || quote_ident(ic.relname)  as index_name,
    quote_ident(n.nspname) || '.' || quote_ident(t.relname)   as table_name,
    ic.relkind = 'I'                                          as is_partitioned,
    pg_size_pretty(usage.bytes)                               as index_size
from pg_index i
join pg_class ic on ic.oid = i.indexrelid
join pg_class t on t.oid = i.indrelid
join pg_namespace n on n.oid = ic.relnamespace
cross join lateral (
    -- A partitioned index stores nothing itself, so add up its partitions.
    select
        coalesce(sum(pg_stat_get_numscans(part.oid)), 0) as scans,
        coalesce(sum(pg_relation_size(part.oid)), 0)     as bytes
    from (select relid::oid from pg_partition_tree(ic.oid) union select ic.oid) part (oid)
) usage
where n.nspname not like 'pg\_%'      -- skip system and temporary tables
  and n.nspname <> 'information_schema'
  and i.indisvalid
  and not i.indisunique               -- a primary key is unique too
  and not i.indisexclusion
  and not ic.relispartition           -- the index on the parent table stands for these
  and usage.scans = 0
  and not exists (
      select
      from pg_index twin
      join pg_class twin_class on twin_class.oid = twin.indexrelid
      where twin.indexrelid <> i.indexrelid
        and twin.indisvalid
        and twin.indrelid = i.indrelid
        and twin_class.relam = ic.relam
        and twin.indnkeyatts = i.indnkeyatts
        and twin.indkey::text = i.indkey::text
        and twin.indclass::text = i.indclass::text
        and twin.indcollation::text = i.indcollation::text
        and twin.indoption::text = i.indoption::text
        and pg_get_expr(twin.indexprs, twin.indrelid) is not distinct from pg_get_expr(i.indexprs, i.indrelid)
        and pg_get_expr(twin.indpred, twin.indrelid) is not distinct from pg_get_expr(i.indpred, i.indrelid)
  )
order by usage.bytes desc, index_name;
