IF DB_ID(N'workbench_demo') IS NULL
BEGIN
    CREATE DATABASE workbench_demo;
END;
GO

USE workbench_demo;
GO

IF SCHEMA_ID(N'workbench_demo') IS NULL
    EXEC(N'CREATE SCHEMA workbench_demo');
GO

IF OBJECT_ID(N'workbench_demo.departments', N'U') IS NULL
BEGIN
    CREATE TABLE workbench_demo.departments
    (
        department_id int NOT NULL CONSTRAINT pk_departments PRIMARY KEY,
        department_name nvarchar(50) NOT NULL CONSTRAINT uq_department_name UNIQUE,
        city nvarchar(50) NULL
    );
END;
GO

IF OBJECT_ID(N'workbench_demo.employees', N'U') IS NULL
BEGIN
    CREATE TABLE workbench_demo.employees
    (
        employee_id int NOT NULL CONSTRAINT pk_employees PRIMARY KEY,
        department_id int NOT NULL,
        full_name nvarchar(80) NOT NULL,
        salary decimal(10, 2) NULL CONSTRAINT ck_employee_salary CHECK (salary >= 0),
        hired_on date NOT NULL,
        email nvarchar(100) NULL,
        CONSTRAINT fk_employee_department FOREIGN KEY (department_id)
            REFERENCES workbench_demo.departments(department_id)
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM workbench_demo.departments)
BEGIN
    INSERT INTO workbench_demo.departments (department_id, department_name, city)
    VALUES (10, N'Engineering', N'Seoul'), (20, N'Operations', N'Busan'), (30, N'Finance', NULL);
END;
GO

IF NOT EXISTS (SELECT 1 FROM workbench_demo.employees)
BEGIN
    INSERT INTO workbench_demo.employees (employee_id, department_id, full_name, salary, hired_on, email)
    VALUES
        (1, 10, N'Min Kim', 7200, '2020-03-02', N'min@example.test'),
        (2, 10, N'Jin Park', 6150.50, '2021-06-15', NULL),
        (3, 20, N'Alex Lee', 5100, '2022-10-12', N'alex@example.test'),
        (4, 30, N'Sam Choi', 6200, '2024-01-08', NULL);
END;
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'ix_employees_department' AND object_id = OBJECT_ID(N'workbench_demo.employees'))
    CREATE INDEX ix_employees_department ON workbench_demo.employees (department_id, hired_on DESC);
GO

CREATE OR ALTER VIEW workbench_demo.department_summary AS
SELECT d.department_id, d.department_name, COUNT(e.employee_id) AS employee_count, AVG(e.salary) AS average_salary
FROM workbench_demo.departments AS d
LEFT JOIN workbench_demo.employees AS e ON e.department_id = d.department_id
GROUP BY d.department_id, d.department_name;
GO

IF OBJECT_ID(N'workbench_demo.activity_log', N'U') IS NULL
BEGIN
    CREATE TABLE workbench_demo.activity_log
    (
        event_id int NOT NULL CONSTRAINT pk_activity_log PRIMARY KEY,
        event_name nvarchar(30) NOT NULL,
        created_at datetime2 NOT NULL
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM workbench_demo.activity_log)
BEGIN
    ;WITH event_numbers AS
    (
        SELECT TOP (1205) ROW_NUMBER() OVER (ORDER BY a.object_id, b.object_id) AS event_id
        FROM sys.all_objects AS a
        CROSS JOIN sys.all_objects AS b
    )
    INSERT INTO workbench_demo.activity_log (event_id, event_name, created_at)
    SELECT event_id,
           CASE event_id % 3 WHEN 0 THEN N'REVIEW' WHEN 1 THEN N'IMPORT' ELSE N'EXPORT' END,
           DATEADD(minute, event_id, CONVERT(datetime2, '2025-01-01T00:00:00'))
    FROM event_numbers;
END;
GO

IF OBJECT_ID(N'workbench_demo.edit_sandbox', N'U') IS NULL
BEGIN
    CREATE TABLE workbench_demo.edit_sandbox
    (
        item_id int NOT NULL CONSTRAINT pk_edit_sandbox PRIMARY KEY,
        item_status nvarchar(20) NOT NULL,
        note nvarchar(100) NULL
    );
END;
GO

IF NOT EXISTS (SELECT 1 FROM workbench_demo.edit_sandbox)
BEGIN
    INSERT INTO workbench_demo.edit_sandbox (item_id, item_status, note)
    VALUES (1, N'OPEN', N'Try updating this row and rolling back.'),
           (2, N'READY', N'Try committing a change here.');
END;
GO
