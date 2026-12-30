WITH event_pairs AS (
    SELECT /*+ NO_MERGE */
           a.event_id,
           COUNT(b.event_id) AS nearby_events,
           SUM(CASE WHEN b.event_name = a.event_name THEN 1 ELSE 0 END) AS same_name_nearby
    FROM workbench_demo.activity_log a
    LEFT JOIN workbench_demo.activity_log b
      ON ABS(b.event_id - a.event_id) BETWEEN 1 AND 40
    GROUP BY a.event_id
),
scored_events AS (
    SELECT a.event_id,
           a.event_name,
           a.created_at,
           e.full_name,
           d.department_name,
           p.nearby_events,
           p.same_name_nearby,
           (
               SELECT /*+ NO_UNNEST */ COUNT(*)
               FROM workbench_demo.activity_log h
               WHERE LOWER(h.event_name) = LOWER(a.event_name)
                 AND TRUNC(h.created_at) = TRUNC(a.created_at)
                 AND h.event_id < a.event_id
           ) AS earlier_same_name
    FROM workbench_demo.activity_log a
    JOIN event_pairs p ON p.event_id = a.event_id
    JOIN workbench_demo.employees e ON e.employee_id = MOD(a.event_id, 4) + 1
    JOIN workbench_demo.departments d ON d.department_id = e.department_id
    WHERE LOWER(a.event_name) LIKE '%e%'
)
SELECT event_id,
       event_name,
       created_at,
       full_name,
       department_name,
       nearby_events,
       same_name_nearby,
       earlier_same_name,
       DENSE_RANK() OVER (
           PARTITION BY department_name
           ORDER BY same_name_nearby DESC, earlier_same_name DESC
       ) AS department_rank
FROM scored_events
ORDER BY earlier_same_name DESC, nearby_events DESC, event_id;
