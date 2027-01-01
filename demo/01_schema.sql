-- A small web shop with problems planted on purpose.
-- Each planted problem is marked with "Planted". Everything else should be healthy.

create extension pg_stat_statements;

create table customers (
    id         int generated always as identity primary key,
    name       text not null,
    email      text not null unique,
    created_at timestamptz not null
);

create table products (
    id       int generated always as identity primary key,
    sku      text not null unique,
    -- Planted: this unique index is never used for reading.
    -- It still keeps the barcodes unique, so it must not be dropped.
    barcode  text not null unique,
    name     text not null,
    category text not null,
    price    numeric(10, 2) not null
);

-- Planted: two indexes that do the same job.
create index products_category_idx on products (category);
create index products_by_category on products (category);

create table orders (
    id          int generated always as identity primary key,
    customer_id int not null references customers,
    status      text not null,
    ordered_at  timestamptz not null
);

create index orders_customer_id_idx on orders (customer_id);

-- Planted: no query uses this index.
create index orders_status_idx on orders (status);

-- Planted: the foreign key on order_id has no index.
create table order_items (
    id         int generated always as identity primary key,
    order_id   int not null references orders,
    product_id int not null references products,
    quantity   int not null
);

create index order_items_product_id_idx on order_items (product_id);

-- Planted: many dead rows. Autovacuum is off here, or it would clean them up.
create table carts (
    id          int generated always as identity primary key,
    customer_id int not null references customers,
    updated_at  timestamptz not null
) with (autovacuum_enabled = false);

create index carts_customer_id_idx on carts (customer_id);

-- Planted: by far the largest table.
create table page_views (
    id        bigint generated always as identity primary key,
    path      text not null,
    referrer  text not null,
    viewed_at timestamptz not null
);
