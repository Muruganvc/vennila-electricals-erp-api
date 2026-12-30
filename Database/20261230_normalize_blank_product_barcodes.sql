-- Barcodes are optional; store blank values as NULL so they do not conflict with the unique index.
BEGIN;

UPDATE products
SET barcode = NULL
WHERE barcode IS NOT NULL AND btrim(barcode) = '';

COMMIT;
