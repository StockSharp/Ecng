# Genetic algorithms for .NET with Ecng.GeneticSharp

Search a parameter space by evaluating a population of candidate solutions. Use chromosomes to encode the candidate and a fitness function to measure the result.

```shell
dotnet add package Ecng.GeneticSharp
```

## Optimize a pair of parameters

1. Define the allowed ranges and represent the two values as genes. Choose a fitness function that rejects invalid combinations.
2. Create a population and supply the fitness, selection, crossover and mutation operators to `GeneticAlgorithm`.
3. Choose a stopping condition, call `Start` and inspect the best chromosome after each generation.

Keep a separate set of cases to check whether the selected parameters generalize beyond the inputs used for optimization.

[Source](https://github.com/StockSharp/Ecng/tree/master/GeneticSharp)
