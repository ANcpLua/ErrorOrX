### New Rules

 Rule ID | Category      | Severity | Notes
---------|---------------|----------|----------------------------------------------------
 EOE037  | ErrorOr.Usage | Warning  | ErrorOr<T>.Value (the union's case) read outside a pattern

### Removed Rules

 Rule ID | Category          | Severity | Notes
---------|-------------------|----------|--------------------------------------------------------------------
 EOE035  | ErrorOr.Endpoints | Warning  | Unused duplicate of EOE025; generator has always reported EOE025

### Changed Rules

 Rule ID | New Category      | New Severity | Old Category      | Old Severity | Notes
---------|-------------------|--------------|-------------------|--------------|----------------------------------------------------------------------
 EOE022  | ErrorOr.Endpoints | Warning      | ErrorOr.Endpoints | Info         | Surface untyped-IResult fallback in normal builds (was invisible at Info)
 EOE030  | ErrorOr.Endpoints | Warning      | ErrorOr.Endpoints | Info         | Surface silent "endpoint missing versioning" in normal builds (was invisible at Info)
