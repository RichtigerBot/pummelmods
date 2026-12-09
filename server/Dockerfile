FROM python:3.13-alpine
RUN adduser -D -u 10001 avatars && mkdir /data && chown avatars /data
COPY avatar_server.py /app/avatar_server.py
USER avatars
ENV AVS_DATA=/data AVS_PORT=8080 PYTHONUNBUFFERED=1
VOLUME /data
EXPOSE 8080
HEALTHCHECK --interval=30s --timeout=3s CMD wget -qO- http://127.0.0.1:8080/v1/health >/dev/null || exit 1
CMD ["python", "/app/avatar_server.py"]
