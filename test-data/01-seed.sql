WHENEVER SQLERROR EXIT SQL.SQLCODE
CONNECT WORKBENCH_DEMO/WorkbenchDemo123@//localhost:1521/FREEPDB1

CREATE TABLE departments (
    department_id NUMBER(4) CONSTRAINT pk_departments PRIMARY KEY,
    department_name VARCHAR2(50 CHAR) CONSTRAINT uq_department_name UNIQUE NOT NULL,
    city VARCHAR2(50 CHAR)
);

CREATE TABLE employees (
    employee_id NUMBER(6) CONSTRAINT pk_employees PRIMARY KEY,
    department_id NUMBER(4) NOT NULL,
    full_name VARCHAR2(80 CHAR) NOT NULL,
    salary NUMBER(10, 2) CONSTRAINT ck_employee_salary CHECK (salary >= 0),
    hired_on DATE NOT NULL,
    email VARCHAR2(100 CHAR),
    CONSTRAINT fk_employee_department FOREIGN KEY (department_id) REFERENCES departments(department_id)
);

CREATE INDEX ix_employees_department ON employees (department_id, hired_on DESC);

INSERT ALL
    INTO departments VALUES (10, 'Engineering', 'Seoul')
    INTO departments VALUES (20, 'Operations', 'Busan')
    INTO departments VALUES (30, 'Finance', NULL)
SELECT 1 FROM dual;

INSERT ALL
    INTO employees VALUES (1, 10, 'Min Kim', 7200, DATE '2020-03-02', 'min@example.test')
    INTO employees VALUES (2, 10, 'Jin Park', 6150.50, DATE '2021-06-15', NULL)
    INTO employees VALUES (3, 20, 'Alex Lee', 5100, DATE '2022-10-12', 'alex@example.test')
    INTO employees VALUES (4, 30, 'Sam Choi', 6200, DATE '2024-01-08', NULL)
SELECT 1 FROM dual;

CREATE VIEW department_summary AS
SELECT d.department_id, d.department_name, COUNT(e.employee_id) AS employee_count, AVG(e.salary) AS average_salary
FROM departments d
LEFT JOIN employees e ON e.department_id = d.department_id
GROUP BY d.department_id, d.department_name;

CREATE TABLE activity_log (
    event_id NUMBER(6) CONSTRAINT pk_activity_log PRIMARY KEY,
    event_name VARCHAR2(30 CHAR) NOT NULL,
    created_at TIMESTAMP NOT NULL
);

INSERT INTO activity_log (event_id, event_name, created_at)
SELECT LEVEL, CASE MOD(LEVEL, 3) WHEN 0 THEN 'REVIEW' WHEN 1 THEN 'IMPORT' ELSE 'EXPORT' END,
       TIMESTAMP '2025-01-01 00:00:00' + NUMTODSINTERVAL(LEVEL, 'MINUTE')
FROM dual
CONNECT BY LEVEL <= 1205;

CREATE TABLE edit_sandbox (
    item_id NUMBER(4) CONSTRAINT pk_edit_sandbox PRIMARY KEY,
    item_status VARCHAR2(20 CHAR) NOT NULL,
    note VARCHAR2(100 CHAR)
);

INSERT INTO edit_sandbox VALUES (1, 'OPEN', 'Try updating this row and rolling back.');
INSERT INTO edit_sandbox VALUES (2, 'READY', 'Try committing a change here.');
COMMIT;
