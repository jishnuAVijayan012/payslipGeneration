#!/bin/sh
# Nightly dump, keeps 14 days. A failed dump leaves no file behind and exits non-zero.
set -e
f=/backups/payslip-$(date +%Y%m%d-%H%M).sql
mysqldump -h db -uroot -p"$MYSQL_ROOT_PASSWORD" --single-transaction --routines payslip > "$f" || { rm -f "$f"; echo "backup failed" >&2; exit 1; }
gzip "$f"
find /backups -name 'payslip-*.sql.gz' -mtime +14 -delete
