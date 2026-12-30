-- Support the default date-ordered movement, return, and payment list queries.
BEGIN;

CREATE INDEX IF NOT EXISTS ix_stock_movements_occurred_id
    ON stock_movements (occurred_at DESC, id DESC);
CREATE INDEX IF NOT EXISTS ix_sales_returns_date_id
    ON sales_returns (return_date DESC, id DESC);
CREATE INDEX IF NOT EXISTS ix_purchase_returns_date_id
    ON purchase_returns (return_date DESC, id DESC);
CREATE INDEX IF NOT EXISTS ix_customer_payments_paid_id
    ON customer_payments (paid_at DESC, id DESC);
CREATE INDEX IF NOT EXISTS ix_supplier_payments_paid_id
    ON supplier_payments (paid_at DESC, id DESC);

COMMIT;
