-- The ten largest tables and indexes. The partitions of a table or index count as one.
-- The size of a table includes its long values (TOAST), but not its indexes.
with sizes as (
    select
        coalesce(pg_partition_root(c.oid)::oid, c.oid) as oid,
        sum(pg_table_size(c.oid))                      as bytes
    from pg_class c
    join pg_namespace n on n.oid = c.relnamespace
    where c.relkind in ('r', 'm', 'i')    -- tables, materialized views and indexes
      and n.nspname not like 'pg\_%'      -- skip system and temporary tables
      and n.nspname <> 'information_schema'
    group by 1
)
select
    quote_ident(n.nspname) || '.' || quote_ident(c.relname)   as name,
    quote_ident(n.nspname) || '.' || quote_ident(t.relname)   as table_of_index,
    c.relkind = 'm'                                           as is_materialized_view,
    pg_size_pretty(sizes.bytes)                               as size,
    sizes.bytes::bigint                                       as bytes
from sizes
join pg_class c on c.oid = sizes.oid
join pg_namespace n on n.oid = c.relnamespace
left join pg_index i on i.indexrelid = c.oid
left join pg_class t on t.oid = i.indrelid
where sizes.bytes > 0
order by sizes.bytes desc, name
limit 10;
