-- Run in SQL Server and enable Diff mode in the result grid.
-- Each row is a snapshot of the same order. Keep revision ascending.
-- Changes by revision: 2 status, 3 shipping, 4 pricing and risk,
-- 5 delivery only, 6 same values as 5 apart from revision, 7 returns.
WITH revisions AS
(
    SELECT revision
    FROM (VALUES (1), (2), (3), (4), (5), (6), (7)) AS snapshots(revision)
)
SELECT
    revision,
    'ORD-1042' AS order_id,
    CASE WHEN revision >= 7 THEN 'RETURNED'
         WHEN revision >= 5 THEN 'DELIVERED'
         WHEN revision >= 2 THEN 'CONFIRMED'
         ELSE 'DRAFT' END AS order_status,
    'Web' AS sales_channel,
    'Retail' AS sales_segment,
    'CUST-0081' AS customer_id,
    'Sample customer' AS customer_name,
    'KR' AS customer_country,
    'Seoul' AS customer_city,
    'Standard' AS customer_tier,
    'SKU-372' AS sku,
    'Mechanical keyboard' AS product_name,
    'Accessories' AS category,
    'Black' AS color,
    'ANSI' AS layout,
    'WH-SEOUL' AS warehouse,
    'A-03' AS bin_code,
    2 AS quantity,
    'EA' AS unit,
    'KRW' AS currency,
    120000 AS unit_price,
    240000 AS subtotal,
    CASE WHEN revision >= 4 THEN 20000 ELSE 0 END AS discount_amount,
    0 AS tax_amount,
    CASE WHEN revision >= 4 THEN 220000 ELSE 240000 END AS order_total,
    'Card' AS payment_method,
    'PAY-1042' AS payment_reference,
    'Same as billing' AS shipping_address,
    'Seoul' AS shipping_city,
    '04524' AS postal_code,
    CASE WHEN revision >= 3 THEN 'Express' ELSE 'Standard' END AS shipping_method,
    CASE WHEN revision >= 3 THEN 'Parcel Express' ELSE 'Parcel Post' END AS carrier,
    CASE WHEN revision >= 3 THEN 'TRACK-1042' END AS tracking_number,
    'Leave at reception' AS delivery_instruction,
    CAST('2026-12-21' AS date) AS ordered_on,
    CASE WHEN revision >= 3 THEN CAST('2026-12-22' AS date) END AS shipped_on,
    CASE WHEN revision >= 5 THEN CAST('2026-12-23' AS date) END AS delivered_on,
    'Online' AS source_system,
    'Checkout' AS source_event,
    'BATCH-121' AS import_batch,
    'Team A' AS assigned_team,
    CASE WHEN revision >= 4 THEN 'Reviewed' ELSE 'Pending' END AS risk_status,
    'Normal' AS priority,
    0 AS retry_count,
    CASE WHEN revision >= 7 THEN 'RET-1042' END AS return_id,
    CASE WHEN revision >= 7 THEN 'Wrong layout' END AS return_reason,
    CASE WHEN revision >= 7 THEN 220000 END AS refund_amount,
    CASE WHEN revision >= 7 THEN 'Refund requested' END AS processing_note
FROM revisions
ORDER BY revision;
