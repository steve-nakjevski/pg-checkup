-- Foreign keys without an index on the referencing columns.
--
-- An index counts when all of these are true:
--   * it is valid, and it is a btree or hash index
--   * its first columns are the foreign key columns, in any order
--   * it covers every row, or leaves out only rows where a key column is null
select
    quote_ident(n.nspname) || '.' || quote_ident(t.relname)   as table_name,
    fk.conname::text                                          as constraint_name,
    cols.list                                                 as column_list,
    quote_ident(pn.nspname) || '.' || quote_ident(p.relname)  as referenced_table,
    t.relkind = 'p'                                           as is_partitioned,
    pg_size_pretty(size.bytes)                                as table_size
from pg_constraint fk
join pg_class t on t.oid = fk.conrelid
join pg_namespace n on n.oid = t.relnamespace
join pg_class p on p.oid = fk.confrelid
join pg_namespace pn on pn.oid = p.relnamespace
cross join lateral (
    select
        string_agg(quote_ident(a.attname), ', ' order by k.position) as list,
        array_agg('(' || quote_ident(a.attname) || ' IS NOT NULL)')  as not_null_filters
    from unnest(fk.conkey) with ordinality as k (attnum, position)
    join pg_attribute a on a.attrelid = fk.conrelid and a.attnum = k.attnum
) cols
cross join lateral (
    -- A partitioned table stores nothing itself, so add up its partitions.
    select case
        when t.relkind = 'p'
            then (select coalesce(sum(pg_table_size(relid)), 0) from pg_partition_tree(t.oid))
        else pg_table_size(t.oid)
    end as bytes
) size
where fk.contype = 'f'
  and fk.conparentid = 0        -- skip the copies PostgreSQL makes for partitions
  and t.relpersistence <> 't'   -- skip temporary tables
  and not exists (
      select
      from pg_index i
      join pg_class ic on ic.oid = i.indexrelid
      join pg_am am on am.oid = ic.relam
      where i.indrelid = fk.conrelid
        and i.indisvalid
        and am.amname in ('btree', 'hash')
        and i.indnkeyatts >= cardinality(fk.conkey)
        -- indkey starts at position 0
        and (i.indkey::int2[])[0:cardinality(fk.conkey) - 1] @> fk.conkey
        and (i.indpred is null
             or pg_get_expr(i.indpred, i.indrelid) = any (cols.not_null_filters))
  )
order by size.bytes desc, table_name, constraint_name;
