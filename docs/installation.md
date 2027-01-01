# Installing GrandNode

GrandNode can be installed in a few different ways. The `develop` branch is the development version of
GrandNode and may be unstable. The `main` branch contains the latest stable version. You can also download a
specific stable version from the [Releases](https://github.com/grandnode/grandnode2/releases) page or switch
to a release branch.

* [Docker](#docker)
* [Running more than one instance](#running-more-than-one-instance)
* [Open locally in an IDE](#open-locally-in-an-ide)
* [Host on a Linux server](#host-on-a-linux-server)

For the tools and versions you need, see [Prerequisites](../README.md#prerequisites).

## Docker

```bash
docker run -d -p 127.0.0.1:27017:27017 --name mongodb mongo
docker run -d -p 80:8080 --name grandnode2 --link mongodb:mongo -v grandnode_images:/app/wwwroot/assets/images -v grandnode_appdata:/app/App_Data grandnode/grandnode2
```

The installer (see [First run](#first-run)) runs inside the container, where MongoDB is reached through the link
name, not `localhost`: enter `mongodb://mongo:27017/grandnode` as the connection string.

To run a specific stable version, pull its tag, where `x.xx` is a GrandNode release number:

```bash
docker pull grandnode/grandnode2:x.xx
```

### Serving the store over HTTPS

The image listens on plain HTTP, and the settings that depend on HTTPS are off, so that the command above works
without a certificate. On a server, terminate TLS in a proxy or load balancer in front of the application and turn
them on:

```bash
-e Security__UseForwardedHeaders=true \
-e Security__ForwardedHeadersKnownNetworks__0=10.0.0.0/8 \
-e Security__CookieSecurePolicyAlways=true \
-e Security__UseDefaultSecurityHeaders=true
```

* `UseForwardedHeaders` tells the application that the visitor uses `https`, see
  [Behind a load balancer](#behind-a-load-balancer) for the address or network to list. Set it up first: with
  `CookieSecurePolicyAlways` on, pages with forms fail when the application sees a request as plain `http`.
* `CookieSecurePolicyAlways` marks every cookie `Secure`, so signing in and the cart no longer work over plain HTTP.
  Without it a cookie is marked `Secure` only when the application sees its request as `https`.
* `UseDefaultSecurityHeaders` adds `Strict-Transport-Security` (one year, subdomains included), a content security
  policy that upgrades `http` resources to `https`, and the other headers listed in `App_Data/appsettings.json`.
  Browsers remember `Strict-Transport-Security`, so turn it on once the site and its subdomains all work over HTTPS.

Redirect `http` to `https` in the proxy. Where the application itself receives the plain HTTP requests, set
`Security__UseHttpsRedirection=true`.

Outside the Development environment the application logs a warning at startup while secure cookies, HSTS or the
security headers are off. A store that is meant to be served over plain HTTP can ignore it.

## Running more than one instance

Give every instance the connection string with the `ConnectionStrings:Mongodb` setting
(`ConnectionStrings__Mongodb` as an environment variable) rather than through a copy of `App_Data/Settings.cfg`.
With this setting the installer asks only for the administrator account and the sample data: on an empty database it
installs into the configured one and writes no `Settings.cfg`. The connection string has to name the database, as in
`mongodb://mongo:27017/grandnode`. The company details, which the installer leaves empty then, are edited on the store
in the admin panel.

Run the installation with only one instance started, restart that instance when it is done, and then start the
others. An instance that served a request before the installation remembers that there was no database and keeps
redirecting to `/install` until it is restarted.

### Cache

Every instance keeps its own memory cache. Without a message bus, a change saved on one instance (a product, a
setting, a translation) stays stale on the others until their cache entries expire. Turn on the Redis
publish/subscribe bus on every instance, so each one clears the same cache keys. With Docker, start Redis next to
MongoDB and link it to every instance:

```bash
docker run -d --name redis redis
```

```bash
--link redis:redis \
-e Redis__RedisPubSubEnabled=true \
-e Redis__RedisPubSubConnectionString=redis:6379 \
-e Redis__RedisPubSubChannel=grandnode
```

### Data protection keys

Sign-in cookies, antiforgery tokens and other protected values are encrypted with ASP.NET Core data protection
keys. By default the keys are kept in `App_Data/DataProtectionKeys`. Unless every instance mounts the same
`App_Data`, each instance has its own keys, and a cookie issued by one instance is rejected by another. Share the
keys in one of these ways:

* `Redis:PersistKeysToRedis = true` with `Redis:PersistKeysToRedisUrl`;
* `Azure:PersistKeysToAzureBlobStorage = true` with `Azure:PersistKeysAzureBlobStorageConnectionString`,
  `Azure:DataProtectionContainerName` and `Azure:DataProtectionBlobName`. `Azure:PersistKeysToAzureKeyVault = true`
  keeps the keys in the same blob and also encrypts them with the Key Vault key in `Azure:KeyIdentifier`, so it needs
  all of these settings plus `KeyIdentifier`;
* `Security:KeyPersistenceLocation` pointing at a folder every instance can reach.

Only the Redis option names the application. With the Azure or folder options, the keys of an instance are also
bound to its installation folder, so every instance has to run from the same path (in containers it is always
`/app`). Two servers that publish GrandNode to different folders reject each other's cookies even with shared keys.

### Files

Files GrandNode writes at runtime (sitemap XML files, custom CSS/JS, uploaded images, thumbnails) live in `wwwroot`
by default, so with several instances each one only sees its own. Point
`Application:MediaPath` at a volume shared by all instances (ReadWriteMany in Kubernetes: Azure Files, EFS, NFS):

```bash
docker run -d -p 80:8080 --name grandnode2 --link mongodb:mongo \
  -e Application__MediaPath=/app/media -v grandnode_media:/app/media \
  -v grandnode_appdata:/app/App_Data grandnode/grandnode2
```

Files that ship with the build stay in `wwwroot` and are used until the shop overwrites them. When switching an
existing installation, **move** (not copy) `wwwroot/assets/custom`, `wwwroot/assets/images/uploaded`,
`wwwroot/sitemap*.xml` and, with pictures stored on disk, the
`wwwroot/assets/images/*_0.*` originals into the same paths under the media path, then stop mounting the old
`wwwroot/assets/images` volume. With the `Directory` setting configured, both sides carry it as a prefix: move
`wwwroot/{Directory}/assets/custom` to `{MediaPath}/{Directory}/assets/custom`, and so on. Without the move, each
instance serves its own copy of the sitemap until the sitemap task runs again. A file left behind in `wwwroot` keeps
being served after it is deleted in the admin, because the shop only deletes on the media path. Thumbnails are
regenerated on the media path.

### Behind a load balancer

Turn on `Security:UseForwardedHeaders`, so the application sees the visitor's address and the `https` scheme
from `X-Forwarded-For` and `X-Forwarded-Proto`. ASP.NET Core applies these headers only from a trusted proxy:
loopback, plus the addresses in `Security:ForwardedHeadersKnownProxies` and the CIDR networks in
`Security:ForwardedHeadersKnownNetworks`. A load balancer or ingress on another host has to be listed there. If it
isn't, every visitor gets the proxy's address, and the per-IP rate limits and the admin IP allow-list see only
the proxy. `X-Forwarded-Host` is not applied, so the proxy has to pass the original `Host` header.

```bash
-e Security__UseForwardedHeaders=true \
-e Security__ForwardedHeadersKnownNetworks__0=10.0.0.0/8
```

With several instances, turn on session affinity (sticky sessions) in the load balancer. The HTTP session is kept in
the memory of the instance that created it, and the two-factor sign-in, connecting an account to an OpenID Connect
sign-in and the Braintree card payment read it in a later request. When that request reaches another instance, the
step fails: a two-factor sign-in, for example, returns to the login page.

### Scheduled tasks

Scheduled tasks need no setup: every instance runs the scheduler, and each due run is claimed in the database by
exactly one of them. The claiming instance holds a lease on the task while it runs (renewed every minute, five
minutes long), so a run that takes longer than the task's interval is not started again elsewhere, and a run whose
instance died is picked up once the lease runs out.

To keep a task on particular instances, set **Leased by machine name** on the task in the admin. In a container the
machine name is the hostname, which changes on every deployment, so give those instances a stable name with
`Application:InstanceName` and enter that name instead. Several instances may share it; one of them runs each due
task:

```bash
docker run -d --name grandnode2-worker --link mongodb:mongo \
  -e ConnectionStrings__Mongodb=mongodb://mongo:27017/grandnode \
  -e Application__MediaPath=/app/media -v grandnode_media:/app/media \
  -e Application__InstanceName=worker grandnode/grandnode2
```

The command shows only what makes the worker a worker. Give it the same connection string, media path, Redis cache
bus and data protection keys as the other instances, as described above: without the cache bus, what its tasks
change stays stale in the caches of the other instances.

## Open locally in an IDE

Extract the source code package downloaded from the Releases tab to a folder (or clone the repository), and open
`GrandNode.slnx`. Build the whole solution - that compiles the modules and plugins into the web project's output
as well - then set `Grand.Web` as the startup project and run it. See [Development](development.md) for the
command line equivalent and for the frontend build.

## Host on a Linux server

Before you start, install and configure the nginx server, MongoDB 4.0+ and the .NET SDK that `global.json` of
the branch you check out names. `global.json` uses `rollForward: latestPatch`, so the SDK has to be from the same
feature band: for `10.0.301` that is 10.0.301 or a later 10.0.3xx.

```bash
mkdir ~/source
cd ~/source
git clone -b x.xx https://github.com/grandnode/grandnode2.git
```

```bash
cd ~/source/grandnode2
dotnet restore GrandNode.slnx
```

Now rebuild all modules and plugins and publish the application. Each module and plugin copies itself into the
web project's output, so they have to be built *before* the publish step:

```bash
for module in src/Modules/*; do dotnet build "$module" -c Release; done
for plugin in src/Plugins/*; do dotnet build "$plugin" -c Release; done
dotnet publish src/Web/Grand.Web -c Release -o /var/webapps/grandnode
```

Optional: create the service file, to automatically restart your application.

```bash
sudo vi /etc/systemd/system/grandnode.service
```

Paste the following content, and save changes:

```ini
[Unit]
Description=GrandNode

[Service]
WorkingDirectory=/var/webapps/grandnode
ExecStart=/usr/bin/dotnet /var/webapps/grandnode/Grand.Web.dll
Restart=always
RestartSec=10
SyslogIdentifier=dotnet-grandnode
User=www-data
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=ASPNETCORE_URLS=http://127.0.0.1:5000
Environment=Security__UseForwardedHeaders=true
Environment=Security__ForwardedHeadersKnownProxies__0=127.0.0.1

[Install]
WantedBy=multi-user.target
```

`ASPNETCORE_URLS` is the address nginx forwards to. Without it, Kestrel listens on its default,
`http://localhost:5000`. `Security__UseForwardedHeaders` makes the application read the visitor's address and the
`https` scheme from nginx. Loopback is trusted anyway; listing `127.0.0.1` in `ForwardedHeadersKnownProxies` only
keeps the startup from warning that no proxy is listed. With nginx on another host, list its address instead, see
[Behind a load balancer](#behind-a-load-balancer).

Enable the service and start GrandNode:

```bash
sudo systemctl enable grandnode.service
sudo systemctl start grandnode.service
```

A minimal nginx site that forwards to the application:

```nginx
server {
    listen 80;
    server_name example.com;
    client_max_body_size 32m;

    location / {
        proxy_pass http://127.0.0.1:5000;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
    }
}
```

`client_max_body_size` raises the nginx limit of 1 MB, above which an upload fails with a 413 error before it reaches
the application. The application has its own limits: `Application:MaxRequestBodySize` (10 MB in the shipped
`appsettings.json`), and 32 MB for one upload in the admin file manager. If you raise `MaxRequestBodySize` above
32 MB, raise the nginx value too.

Pass the original `Host` header: the application matches it against the store's *Hosts* and does not apply
`X-Forwarded-Host`. Add TLS (for example with certbot) so the store is served over `https`, then turn on the settings
of [Serving the store over HTTPS](#serving-the-store-over-https).

The forwarded headers are not applied until the database is configured, so an installation through nginx saves the
address of the store as `http://`, also when you open `/install` over `https`. After the installation, restart the
application, edit the store in the admin panel and change its **Url** to `https://`. Its primary domain follows.
Links in e-mails and the sitemap use that address.

## First run

On the first run the application redirects to `/install`, where you enter the MongoDB connection string (for
example `mongodb://localhost/grandnode`) and the administrator account, and choose whether to load the sample
data. The installer writes the connection string to `App_Data/Settings.cfg` - delete that file to run the
installer again against a fresh database.

To leave the database out of the form, for example on a prepared server, set the `ConnectionStrings__Mongodb`
environment variable before the first run, see
[Running more than one instance](#running-more-than-one-instance).

Until the store is installed, anyone who can open `/install` can install it. On a server reachable from the internet,
set a setup code with the `Installer__SetupCode` environment variable, for example the output of
`openssl rand -hex 16`. The page then asks for the code and refuses the installation without it. The number of attempts
is not limited, so use a long random value, a different one for every server, and keep it where only the owner of the
server can read it. The code has no effect once the store is installed.

The application has to be restarted after the installation. Set `Installer__RestartAfterInstall=true` to have it stop by
itself when the installation is done; the page then waits for the application and opens the store. The application only
stops, so use the setting where something starts it again, also after a normal exit: a container with
`--restart unless-stopped` (`on-failure` is not enough), or a systemd service with `Restart=always`.

When an installation fails or is stopped halfway, open `/install` and install again: what the unfinished one left in
the database is removed first. A database that already holds a store, or tables of the same names from another
application, is never touched.
