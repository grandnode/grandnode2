# Best Practice: Architecture

Patterns from `Grand.Infrastructure`, `Grand.Business.*`, `Grand.Domain`. Complementary to `.ai/skills/architecture-review.md`.

Deeper documents split out of this file:

- `.ai/knowledge/request-lifecycle.md` — startup, `IStartupApplication` priorities, middleware order, controller → view path.
- `.ai/knowledge/scoping.md` — store, vendor, customer group, language, and currency boundaries.
- `.ai/knowledge/caching.md` — `ICacheBase`, cache key constants, invalidation.
- `.ai/knowledge/domain-events.md` — commands vs queries vs notifications, handler rules.

---

## Layering

```
Grand.Web / Grand.Module.Api   — HTTP, ViewModels, Controllers
Grand.Business.*               — Use cases, Services, Validators
Grand.Domain                   — Entities, Value objects (no dependencies)
Grand.Data / Grand.Infrastructure — DB access, Caching, Infrastructure
Grand.SharedKernel             — Interfaces and utilities shared across all layers
```

Rules:
- Domain has no dependencies on infrastructure or business layers.
- Business layer depends on Domain and Data abstractions (`IRepository<T>`), not on concrete Mongo types.
- Business layer does not use ASP.NET Core (only Data Protection): HTTP, routing, authentication schemes and the web root belong to `Grand.Web.Common`. `BusinessLayerBoundaryTests` fails otherwise.
- Controllers never contain business logic. They delegate to a business service, a view-model service, or a mediator request, depending on the host — see "Grand.Mediator — when to use it".
- Infrastructure registrations go in `IStartupApplication`, not `Program.cs`.
- Dependencies point inward. Core, business, and web projects never reference a plugin.

---

## Dependency Injection Registration

Implement `IStartupApplication` in each project that owns services. Split registration into private static `Register*` methods:

```csharp
public class StartupApplication : IStartupApplication
{
    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        RegisterOrdersService(services);
        RegisterPaymentsService(services);
    }

    private static void RegisterOrdersService(IServiceCollection services)
    {
        services.AddScoped<IOrderService, OrderService>();
        services.AddScoped<IOrderCalculationService, OrderCalculationService>();
    }

    private static void RegisterPaymentsService(IServiceCollection services)
    {
        services.AddScoped<IPaymentService, PaymentService>();
    }
}
```

### Lifetimes

| Lifetime | When to use |
|---|---|
| `AddScoped` | Business services, repositories — default choice |
| `AddSingleton` | Stateless infrastructure: `IMongoDatabase`, cache providers, `IAuditInfoProvider` |
| `AddTransient` | Rare; lightweight per-resolve objects with no shared state |
| `AddKeyedScoped` | Scheduled tasks (key must equal `ScheduleTask.ScheduleTaskName`) |

---

## Grand.Mediator — when to use it

The public API of the business layer is the service interface (`I<Noun>Service` in `Grand.Business.Core/Interfaces`). The mediator is not a second way to reach it; it is used for the jobs below and nothing else.

| You need to | Use | Where |
|---|---|---|
| read or write business data (CRUD, rules of one aggregate) | a method on `I<Noun>Service` | `Grand.Business.Core/Interfaces` + `Grand.Business.*/Services` |
| run a use case that coordinates several services or aggregates (place, capture, refund, cancel an order) | a command + handler | `Grand.Business.Core/Commands` + `Grand.Business.*/Commands/Handlers` |
| give plugins a contract to call into core (`RecordRecurringPaymentCycleCommand`) | a command + handler | same |
| keep plugin-loaded providers, or a real DI cycle, out of a service's constructor (`DiscountService` → `GetDiscountAmountProvider`) | `_mediator.Send` from the service, with a comment saying why | same |
| build a storefront page's view model | a query + handler | `Grand.Web/Features/Models` + `Features/Handlers` |
| handle a storefront form post that needs web-layer work | a command + handler | `Grand.Web/Commands/Models` + `Commands/Handler` |
| run a storefront action that is one business-service call | the service, straight from the controller | — |
| build an admin screen (Admin, Store, Vendor) | an `I<Thing>ViewModelService` in `Grand.Web.AdminShared`; the admin hosts define no request handlers | `Grand.Web.AdminShared/Services` |
| serve an API endpoint | a command per write, `GetGenericQuery<TDto, TEntity>` for reads | `Grand.Module.Api/Commands` |
| let unknown code or a plugin react to a change | an `INotification` published by the owning service after the write | see `.ai/knowledge/domain-events.md` |

Rules:

- **One entry point per operation.** A read or write is reached through a service method *or* a request, never both. A service method that only builds a query and sends it (`IOrderService.SearchOrders` → `GetOrderQuery`) is an existing duplicate; do not add new ones, and do not call such a query directly from new code — call the service.
- **A query does not change state; a command does.** Name a request by what it does, not by what it returns.
- A query handler may compose other queries (a category page sends the queries for its sub-models), but it does not send commands.
- Do not route one business service to another through the mediator when constructor injection works. If `Send` from a service is needed, the comment states the cycle or the plugin boundary it avoids.
- Requests are not an extension point: a request has exactly one handler, and the first registration wins. Plugins extend core through notifications and provider interfaces.
- `Grand.Mediator` has no pipeline behaviours, pre/post-processors or stream requests. Do not add them, and do not build cross-cutting concerns (authorization, caching, validation) into handlers instead of the layer that owns them.

Known exceptions, left as they are: the storefront search handlers (`GetSearchHandler`, `GetSearchAutoCompleteHandler`) record search-term statistics, and `GetShippingMethodHandler` stores the offered shipping options on the customer; the `Get*TokensCommand` requests in `Grand.Business.Messages` and `GetSitemapXmlCommand` are reads named as commands. Do not copy these patterns.

### Command

```csharp
// in Grand.Business.Core/Commands/
public class MaxOrderNumberCommand : IRequest<int?>
{
    public int? OrderNumber { get; set; }
}

// in Grand.Business.Checkout/Commands/Handlers/
public class MaxOrderNumberCommandHandler : IRequestHandler<MaxOrderNumberCommand, int?>
{
    public async Task<int?> Handle(MaxOrderNumberCommand request, CancellationToken cancellationToken)
    {
        // write logic
    }
}
```

### Query

```csharp
// in Grand.Business.Core/Queries/
public class GetSuggestedProductsQuery : IRequest<IList<Product>>
{
    public string[] CustomerTagIds { get; set; }
    public int ProductsNumber { get; set; }
}
```

Business command/query definitions belong in `Grand.Business.Core`; handlers belong in the relevant `Grand.Business.*` project.

---

## Domain Events

Publish domain events after every repository mutation so event handlers can react (cache clearing, side effects, integrations).

```csharp
await _repository.InsertAsync(entity);
await _mediator.EntityInserted(entity);

await _repository.UpdateAsync(entity);
await _mediator.EntityUpdated(entity);

await _repository.DeleteAsync(entity);
await _mediator.EntityDeleted(entity);
```

Event handlers implement `INotificationHandler<EntityInserted<T>>` (or Updated/Deleted). Place them in `Grand.Business.*/Events/Handlers/`.

Handler failure semantics, re-entrancy, and the missing-ambient-context trap are covered in `.ai/knowledge/domain-events.md`.

---

## Anti-Patterns

| Anti-pattern | Correct |
|---|---|
| Business logic in a controller | Move it to a business service (or a command, for a multi-service use case) — see "Grand.Mediator — when to use it" |
| A service method that only builds a query and sends it, next to callers that send the query directly | One entry point: the service method |
| `_mediator.Send` from a service to reach another service it could inject | Constructor injection |
| Registering services in `Program.cs` | Register in `IStartupApplication.ConfigureServices` |
| Injecting `IMongoDatabase` into a business service | Inject `IRepository<T>` |
| Forgetting `_mediator.EntityUpdated` after `_repo.UpdateAsync` | Always publish after every mutation |
| Singleton service with `IRepository<T>` dependency | `IRepository<T>` is Scoped — its consumer must also be Scoped |
| Caching in a controller or mediator handler | Cache in the business service, around the repository call |
| Reading `IWorkContext` from a scheduled task or migration | Pass store/customer explicitly — there is no ambient context |
| A cache key that omits the store id for store-scoped data | Include every variable that changes the result |
| Injecting `HttpContext` or `IHttpContextAccessor` into a business service | The business layer must not reference ASP.NET Core; pass the value (store, customer, language) or the `CancellationToken` explicitly |
| Passing `HttpContext` as a method parameter | Inject `IHttpContextAccessor` (web layer) or the specific value — a request object is not a data type |
| Resolving services from `IServiceProvider` or `HttpContext.RequestServices` in a controller or service | Constructor injection; `IMigration.UpgradeProcess(IServiceProvider)` is the signature-driven exception |
