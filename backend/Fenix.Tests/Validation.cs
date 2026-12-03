using Xunit;using Fenix.Application;
public class Validation {
 [Theory][InlineData("Acme","ACME",true)][InlineData("","ACME",false)][InlineData("Acme"," ",false)]
 public void Validates(string name,string code,bool expected)=>Assert.Equal(expected,TenantCommands.Valid(new(name,code,true)));
}