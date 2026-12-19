FROM golang:1.22-alpine AS builder
WORKDIR /src
COPY go.mod .
COPY cmd ./cmd
COPY internal ./internal
RUN CGO_ENABLED=0 GOOS=linux go build -ldflags="-s -w" -o /out/match-server ./cmd/match-server

FROM gcr.io/distroless/static-debian12:nonroot
COPY --from=builder /out/match-server /match-server
USER nonroot:nonroot
EXPOSE 7777/udp
ENTRYPOINT ["/match-server"]
