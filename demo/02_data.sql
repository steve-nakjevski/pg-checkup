-- Invented data. It is the same every time.

insert into customers (name, email, created_at)
select 'Customer ' || n, 'customer' || n || '@example.com', now() - n * interval '1 hour'
from generate_series(1, 10000) n;

insert into products (sku, barcode, name, category, price)
select 'SKU-' || n, lpad(n::text, 13, '0'), 'Product ' || n, 'Category ' || n % 50, 5 + n % 200
from generate_series(1, 2000) n;

insert into orders (customer_id, status, ordered_at)
select 1 + n % 10000, (array['new', 'paid', 'sent', 'returned'])[1 + n % 4], now() - n * interval '5 minutes'
from generate_series(1, 50000) n;

insert into order_items (order_id, product_id, quantity)
select 1 + n % 50000, 1 + n % 1999, 1 + n % 3
from generate_series(1, 150000) n;

insert into carts (customer_id, updated_at)
select 1 + n % 10000, now() - n * interval '1 minute'
from generate_series(1, 50000) n;

insert into page_views (path, referrer, viewed_at)
select '/products/' || n % 2000, 'https://www.example.com/search?q=product+' || n % 2000, now() - n * interval '10 seconds'
from generate_series(1, 400000) n;

vacuum analyze;

-- Forget the work done so far, so the statistics show only the activity in the next file.
select pg_stat_reset();
analyze;
