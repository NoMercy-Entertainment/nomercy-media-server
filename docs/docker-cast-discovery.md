# Cast discovery in Docker

Decision for issue 678.

## Cause

The server finds Cast devices with mDNS multicast. Docker's default bridge network does not pass multicast. The server then sees no device, so nearby cast and `cast_reachable` stay empty.

Every published compose file (`docker-compose.yml` and the amd, intel and nvidia variants) uses the default bridge and publishes port 7626.

## Choice

Option 1: run the container with `network_mode: host`. It is the only option that needs no extra software and no client change.

- Remove the `ports:` block when you switch. A host-network container uses the host port directly.
- The server logs a warning at startup when it runs in a container whose only IPv4 addresses are in the Docker bridge range (172.16.0.0/12).
- Option 2 (an mDNS reflector) stays an advanced setup for people who cannot use host networking.
- Option 3 (clients report the Cast devices they find) is a separate client feature. It is not needed for this fix.

## Compose snippet

```yaml
services:
  nomercy:
    network_mode: host
```
