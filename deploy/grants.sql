-- Run ONCE as MySQL root AFTER the first "migrate" (the tables must exist):
--   docker compose exec -T db mysql -uroot -p"$MYSQL_ROOT_PASSWORD" < deploy/grants.sql
-- Replace the password with the value of MYSQL_APP_PASSWORD. The application account has no DELETE right anywhere,
-- and can only add to the activity log (spec section 11). "migrate" runs with the root account, never with this one.
CREATE USER IF NOT EXISTS 'payslip_app'@'%' IDENTIFIED BY 'CHANGE_ME_SAME_AS_MYSQL_APP_PASSWORD';
GRANT SELECT, INSERT, UPDATE ON payslip.Users           TO 'payslip_app'@'%';
GRANT SELECT, INSERT, UPDATE ON payslip.PasswordResets  TO 'payslip_app'@'%';
GRANT SELECT, INSERT, UPDATE ON payslip.AppSettings     TO 'payslip_app'@'%';
GRANT SELECT, INSERT, UPDATE ON payslip.ImportBatches   TO 'payslip_app'@'%';
GRANT SELECT, INSERT, UPDATE ON payslip.Employees       TO 'payslip_app'@'%';
GRANT SELECT, INSERT, UPDATE ON payslip.FinancialYears  TO 'payslip_app'@'%';
GRANT SELECT, INSERT, UPDATE ON payslip.SalaryMonths    TO 'payslip_app'@'%';
GRANT SELECT, INSERT, UPDATE ON payslip.SalaryLines     TO 'payslip_app'@'%';
GRANT SELECT                 ON payslip.PayslipLines    TO 'payslip_app'@'%';
GRANT SELECT                 ON payslip.SalaryComponents TO 'payslip_app'@'%';
GRANT SELECT, INSERT         ON payslip.ActivityLog     TO 'payslip_app'@'%';
FLUSH PRIVILEGES;
