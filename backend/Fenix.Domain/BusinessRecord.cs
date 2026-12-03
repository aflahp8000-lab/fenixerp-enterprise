namespace Fenix.Domain;
public sealed class BusinessRecord {
 public Guid Id {get;set;} = Guid.NewGuid();
 public Guid TenantId {get;set;}
 public string Kind {get;set;} = "";
 public string Name {get;set;} = "";
 public string Code {get;set;} = "";
 public string Details {get;set;} = "";
 public bool IsActive {get;set;} = true;
}