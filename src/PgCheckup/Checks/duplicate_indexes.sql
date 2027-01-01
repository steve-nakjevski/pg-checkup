-- Indexes that do the same job as another index on the same table.
--
-- Two indexes are identical when they have the same type, columns, order, operator classes,
-- collations, expressions and filter. Keep this the same as in unused_indexes.sql.
--
-- One index of each group stays. That is, in this order:
--   1. one that must not be dropped: a primary key, a unique index, an exclusion constraint,
--      or the part of an index on a partitioned table
--   2. the one that queries use most
--   3. the first one by name
with indexes as (
    select
        quote_ident(n.nspname) || '.' || quote_ident(ic.relname)          as index_name,
        quote_ident(n.nspname) || '.' || quote_ident(t.relname)           as table_name,
        ic.relkind = 'I'                                                  as is_partitioned,
        i.indisprimary                                                    as is_primary,
        i.indisunique or i.indisexclusion or ic.relispartition            as must_stay,
        usage.scans,
        usage.bytes,
        dense_rank() over (order by
            i.indrelid, ic.relam, i.indnkeyatts, i.indkey::text, i.indclass::text,
            i.indcollation::text, i.indoption::text,
            pg_get_expr(i.indexprs, i.indrelid), pg_get_expr(i.indpred, i.indrelid)) as job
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
),
ranked as (
    select
        *,
        first_value(index_name) over best_first as kept_index,
        row_number() over best_first            as position
    from indexes
    window best_first as (partition by job order by is_primary desc, must_stay desc, scans desc, index_name)
)
select
    index_name,
    table_name,
    kept_index,
    is_partitioned,
    pg_size_pretty(bytes) as index_size
from ranked
where position > 1
  and not must_stay
order by bytes desc, index_name;
