-- The queries of a normal day in the shop. Unused indexes, slow queries and dead rows
-- come from activity, so they need this file.
-- \gexec runs each row of the result as its own query.

-- The results are not interesting, only the statistics they leave behind.
\o /dev/null

-- Planted: these leave many dead rows behind in carts.
update carts set customer_id = 1 + (customer_id + 1) % 10000 where id % 5 = 0;
delete from carts where id % 5 in (1, 2);

-- Leave the setup work out of the slow queries.
select pg_stat_statements_reset();

-- Healthy: these queries use an index and are fast.
select format('select * from customers where email = %L', 'customer' || n || '@example.com')
from generate_series(1, 50) n \gexec

select format('select * from products where sku = %L', 'SKU-' || n)
from generate_series(1, 50) n \gexec

select format('select * from products where category = %L', 'Category ' || n % 50)
from generate_series(1, 50) n \gexec

select format('select * from orders where customer_id = %s', n)
from generate_series(1, 50) n \gexec

select format('select o.*, c.name from orders o join customers c on c.id = o.customer_id where o.id = %s', n)
from generate_series(1, 50) n \gexec

select format('select i.*, p.name from order_items i join products p on p.id = i.product_id where p.id = %s', n)
from generate_series(1, 50) n \gexec

select format('select * from carts where customer_id = %s', n)
from generate_series(1, 50) n \gexec

-- Slow because of the missing index: this reads all of order_items.
select format('select * from order_items where order_id = %s', n)
from generate_series(1, 20) n \gexec

-- Planted: a slow query. It searches for text in the middle of a column in the largest table.
select format('select count(*) from page_views where referrer ilike %L', '%product+' || n || '%')
from generate_series(1, 20) n \gexec
