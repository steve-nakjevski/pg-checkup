-- The ten queries that took the most time in total, out of those that ran at least 5 times
-- and took 50 ms or more on average.
--
-- Only queries that "explain" accepts. That leaves out work such as vacuum and create index.
-- The pattern allows comments in front of the query, because some libraries add them.
select
    min(query)                                                            as query,
    to_char(sum(calls), 'FM999,999,999,999,999')                          as calls,
    to_char(sum(total_exec_time) / sum(calls), 'FM999,999,999,999')       as average_ms,
    to_char(sum(total_exec_time) / 1000, 'FM999,999,999,990.0')           as total_seconds
from pg_stat_statements
where dbid = (select oid from pg_database where datname = current_database())
  and query ~* '^(\s|\(|--[^\n]*\n|/\*([^*]|\*+[^*/])*\*+/)*(select|with|insert|update|delete|merge|values|table)\y'
  and query not like '%/* pg-checkup */'    -- skip the queries of this program
group by queryid
having sum(calls) >= 5
   and sum(total_exec_time) / sum(calls) >= 50
order by sum(total_exec_time) desc, query
limit 10;
