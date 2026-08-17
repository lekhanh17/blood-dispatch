using Google.OrTools.Sat;

var model = new CpModel();
var x = model.NewBoolVar("x");
var y = model.NewBoolVar("y");
model.Add(x + y == 1);
model.Maximize(x);

var solver = new CpSolver();
var status = solver.Solve(model);

Console.WriteLine($"Status: {status}");
Console.WriteLine($"x = {solver.Value(x)}, y = {solver.Value(y)}");