ALTER TABLE sales_invoice_lines
    ALTER COLUMN product_id DROP NOT NULL;

ALTER TABLE sales_invoice_lines
    ADD COLUMN IF NOT EXISTS quantity_unit_snapshot character varying(16);
