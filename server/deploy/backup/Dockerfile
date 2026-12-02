# Daily, encrypted copies of the Thre3ways database to a cloud of your choice (any rclone remote: Google Drive,
# OneDrive, Dropbox, S3, Backblaze B2, a WebDAV...). PostgreSQL's own client, so the dump matches the server.
FROM postgres:17-alpine

RUN apk add --no-cache rclone tzdata curl jq \
 && addgroup -S backup && adduser -S -G backup -h /home/backup backup \
 && mkdir -p /backups && chown backup:backup /backups

COPY --chmod=0755 backup.sh /usr/local/bin/thre3ways-backup
COPY --chmod=0755 restore.sh /usr/local/bin/thre3ways-restore

USER backup
VOLUME ["/backups"]
ENTRYPOINT ["/usr/local/bin/thre3ways-backup"]
