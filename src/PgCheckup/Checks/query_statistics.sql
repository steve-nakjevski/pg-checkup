-- Whether pg_stat_statements is ready to use, and whether this user can see every query.
--
-- The extension can live in any schema. This also puts that schema on the search path until
-- the end of the transaction, so that slow_queries.sql finds it.
select
    -- This setting exists only when the server loaded the extension at its start.
    exists (select from pg_settings where name = 'pg_stat_statements.max')  as is_loaded,
    (
        select set_config('search_path', quote_ident(n.nspname), true)
        from pg_extension e
        join pg_namespace n on n.oid = e.extnamespace
        where e.extname = 'pg_stat_statements'
    ) is not null                                                           as is_created,
    pg_has_role(current_user, 'pg_read_all_stats', 'usage')                 as sees_all_queries;
