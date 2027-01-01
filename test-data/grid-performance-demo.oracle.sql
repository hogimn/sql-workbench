-- Grid stress query for the Oracle demo database.
-- Returns 5,000 rows and 30 columns using CTEs, joins, a window function, and computed values.
WITH event_pairs AS
(
    SELECT ROW_NUMBER() OVER (ORDER BY a.event_id, b.event_id) AS row_id,
           a.event_id,
           b.event_id AS paired_event_id,
           a.event_name,
           a.created_at
    FROM activity_log a
    CROSS JOIN activity_log b
    ORDER BY a.event_id, b.event_id
    FETCH FIRST 5000 ROWS ONLY
), enriched AS
(
    SELECT p.row_id,
           p.event_id,
           p.paired_event_id,
           p.event_name,
           p.created_at,
           followup.event_name AS followup_event_name,
           followup.created_at AS followup_created_at,
           department.department_id,
           department.department_name,
           department.city AS department_city,
           employee.employee_id,
           employee.full_name,
           employee.email,
           employee.salary,
           employee.hired_on
    FROM event_pairs p
    JOIN employees employee
      ON employee.employee_id = 1 + MOD(p.row_id - 1, 4)
    JOIN departments department
      ON department.department_id = employee.department_id
    LEFT JOIN activity_log followup
      ON followup.event_id = 1 + MOD(p.paired_event_id, 1205)
)
SELECT row_id,
       event_id,
       paired_event_id,
       event_name,
       created_at,
       followup_event_name,
       followup_created_at,
       department_id,
       department_name,
       department_city,
       employee_id,
       full_name AS employee_name,
       email AS employee_email,
       salary AS employee_salary,
       hired_on,
       1 + MOD(row_id - 1, 12) AS revision_number,
       'ORD-' || LPAD(TO_CHAR(row_id), 6, '0') AS order_number,
       CASE WHEN MOD(event_id, 3) = 0 THEN 'IMPORT'
            WHEN MOD(event_id, 3) = 1 THEN 'REVIEW'
            ELSE 'EXPORT' END AS event_category,
       CASE WHEN MOD(row_id, 11) = 0 THEN 'REVIEW'
            WHEN MOD(row_id, 5) = 0 THEN 'HOLD'
            ELSE 'READY' END AS status_code,
       CASE WHEN MOD(row_id, 7) = 0 THEN 'HIGH' ELSE 'NORMAL' END AS priority,
       1 + MOD(row_id, 9) AS item_count,
       CAST(25 + MOD(event_id, 300) * 1.75 AS NUMBER(12, 2)) AS unit_price,
       CAST(CASE WHEN MOD(row_id, 4) = 0 THEN 12.50 ELSE 0 END AS NUMBER(12, 2)) AS discount_amount,
       CAST((25 + MOD(event_id, 300) * 1.75) * 0.10 AS NUMBER(12, 2)) AS tax_amount,
       CAST((25 + MOD(event_id, 300) * 1.75) * (1 + MOD(row_id, 9)) AS NUMBER(12, 2)) AS gross_amount,
       CASE WHEN MOD(row_id, 4) = 0 THEN 1 ELSE 0 END AS reviewed,
       'GRID-PERF' AS source_system,
       'event ' || event_id || ' paired with ' || paired_event_id AS message_text,
       TRUNC(created_at, 'MM') AS month_bucket,
       MOD(event_id * 1009 + paired_event_id * 9176 + employee_id * 31 + department_id, 2147483647)
           AS row_fingerprint
FROM enriched
ORDER BY row_id;
