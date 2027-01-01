-- Indexes that no query used since the statistics were last reset.
--
-- Left out:
--   * indexes that enforce a rule: primary keys, unique indexes and exclusion constraints
--   * indexes with an identical twin. Only the duplicate check reports those. If both checks
--     did, one could suggest dropping the first index and the other one the second.
--     Keep the comparison the same as in duplicate_indexes.sql.
--
-- An index that a foreign key needs is listed, with the name of the foreign key, and must stay.
-- When only unused indexes serve a foreign key, the smallest of them is the one that stays.
with indexes as materialized (
    select
        i.*,
        ic.relam,
        am.amname,
        pg_get_expr(i.indexprs, i.indrelid)               as expressions,
        pg_get_expr(i.indpred, i.indrelid)                as filter,
        -- The parts of a partitioned index come and go with the index on the parent table.
        coalesce(pg_partition_root(ic.oid)::oid, ic.oid)  as whole_index
    from pg_index i
    join pg_class ic on ic.oid = i.indexrelid
    join pg_am am on am.oid = ic.relam
    join pg_namespace n on n.oid = ic.relnamespace
    where n.nspname not like 'pg\_%'      -- skip system and temporary tables
      and n.nspname <> 'information_schema'
      and i.indisvalid
),
unused as materialized (
    select
        i.indexrelid,
        quote_ident(n.nspname) || '.' || quote_ident(ic.relname)  as index_name,
        quote_ident(n.nspname) || '.' || quote_ident(t.relname)   as table_name,
        ic.relkind = 'I'                                          as is_partitioned,
        usage.bytes
    from indexes i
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
    where i.whole_index = i.indexrelid
      and not i.indisunique               -- a primary key is unique too
      and not i.indisexclusion
      and usage.scans = 0
      and not exists (
          -- A twin of one partition counts too.
          select
          from indexes part
          join indexes twin on twin.indrelid = part.indrelid
          where part.whole_index = i.indexrelid
            and twin.indexrelid <> part.indexrelid
            and twin.relam = part.relam
            and twin.indnkeyatts = part.indnkeyatts
            and twin.indkey::text = part.indkey::text
            and twin.indclass::text = part.indclass::text
            and twin.indcollation::text = part.indcollation::text
            and twin.indoption::text = part.indoption::text
            and twin.expressions is not distinct from part.expressions
            and twin.filter is not distinct from part.filter
      )
),
serves as materialized (
    -- Which index serves which foreign key. Keep this the same as in foreign_keys_without_index.sql.
    -- The copies that PostgreSQL makes of a foreign key for partitions count here,
    -- because an index can exist on one partition only.
    select distinct i.whole_index, fk.oid as foreign_key, fk.conname::text as constraint_name
    from pg_constraint fk
    join indexes i on i.indrelid = fk.conrelid
    where fk.contype = 'f'
      -- When the table it points to is partitioned, there are also copies on the same table. Skip those.
      and not exists (
          select from pg_constraint original
          where original.oid = fk.conparentid and original.conrelid = fk.conrelid)
      and i.amname in ('btree', 'hash')
      and i.indnkeyatts >= cardinality(fk.conkey)
      -- indkey starts at position 0
      and (i.indkey::int2[])[0:cardinality(fk.conkey) - 1] @> fk.conkey
      and (i.filter is null
           or i.filter in (
               select '(' || quote_ident(a.attname) || ' IS NOT NULL)'
               from pg_attribute a
               where a.attrelid = fk.conrelid and a.attnum = any (fk.conkey)))
)
select
    u.index_name,
    u.table_name,
    u.is_partitioned,
    pg_size_pretty(u.bytes) as index_size,
    (
        -- The foreign keys that would have no index without this one.
        select string_agg(distinct s.constraint_name, ', ')
        from serves s
        where s.whole_index = u.indexrelid
          and not exists (
              -- Another index that stays: one that is not in this list, or a smaller one that is.
              select
              from serves other
              left join unused on unused.indexrelid = other.whole_index
              where other.foreign_key = s.foreign_key
                and other.whole_index <> u.indexrelid
                and (unused.indexrelid is null
                     or (unused.bytes, unused.index_name) < (u.bytes, u.index_name))
          )
    )                       as needed_by
from unused u
order by u.bytes desc, u.index_name;
