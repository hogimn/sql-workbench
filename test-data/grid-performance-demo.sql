-- Grid stress query for the SQL Server demo database.
-- Returns 5,000 rows and 30 columns using CTEs, joins, a window function, and computed values.
WITH event_pairs AS
(
    SELECT TOP (5000)
           ROW_NUMBER() OVER (ORDER BY a.event_id, b.event_id) AS row_id,
           a.event_id,
           b.event_id AS paired_event_id,
           a.event_name,
           a.created_at
    FROM workbench_demo.activity_log AS a
    CROSS JOIN workbench_demo.activity_log AS b
    ORDER BY a.event_id, b.event_id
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
    FROM event_pairs AS p
    JOIN workbench_demo.employees AS employee
      ON employee.employee_id = 1 + ((p.row_id - 1) % 4)
    JOIN workbench_demo.departments AS department
      ON department.department_id = employee.department_id
    LEFT JOIN workbench_demo.activity_log AS followup
      ON followup.event_id = 1 + (p.paired_event_id % 1205)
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
       1 + ((row_id - 1) % 12) AS revision_number,
       CONCAT('ORD-', RIGHT(CONCAT('000000', row_id), 6)) AS order_number,
       CASE WHEN event_id % 3 = 0 THEN 'IMPORT'
            WHEN event_id % 3 = 1 THEN 'REVIEW'
            ELSE 'EXPORT' END AS event_category,
       CASE WHEN row_id % 11 = 0 THEN 'REVIEW'
            WHEN row_id % 5 = 0 THEN 'HOLD'
            ELSE 'READY' END AS status_code,
       CASE WHEN row_id % 7 = 0 THEN 'HIGH' ELSE 'NORMAL' END AS priority,
       1 + (row_id % 9) AS item_count,
       CAST(25.00 + (event_id % 300) * 1.75 AS decimal(12, 2)) AS unit_price,
       CAST(CASE WHEN row_id % 4 = 0 THEN 12.50 ELSE 0 END AS decimal(12, 2)) AS discount_amount,
       CAST((25.00 + (event_id % 300) * 1.75) * 0.10 AS decimal(12, 2)) AS tax_amount,
       CAST((25.00 + (event_id % 300) * 1.75) * (1 + (row_id % 9)) AS decimal(12, 2)) AS gross_amount,
       CAST(CASE WHEN row_id % 4 = 0 THEN 1 ELSE 0 END AS bit) AS reviewed,
       'GRID-PERF' AS source_system,
       CONCAT('event ', event_id, ' paired with ', paired_event_id) AS message_text,
       DATEFROMPARTS(YEAR(created_at), MONTH(created_at), 1) AS month_bucket,
       CHECKSUM(event_id, paired_event_id, employee_id, department_id) AS row_fingerprint
FROM enriched
ORDER BY row_id;
