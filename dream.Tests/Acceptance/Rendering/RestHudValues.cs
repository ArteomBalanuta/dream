namespace Dream.Tests.Acceptance.Rendering;

// Tile means (32 x 24 tiles, red, green, blue, base64) of the pictures as 1fbfac0d draws them.
internal static class RestHudValues
{
    public static readonly Dictionary<string, string> Recorded = new()
    {
        ["bar"] =
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSku" +
            "JSouJSkuJSouJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSouJSkuJSouJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSku" +
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSku" +
            "JSouJSkuJSouJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSouJSkuJSouJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSku" +
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSku" +
            "JSouJSkuJSouJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSouJSkuJSouJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSku" +
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSku" +
            "JSouJSkuJSouJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSouJSkuJSouJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSku" +
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSku" +
            "JSouJSkuJSouJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSouJSkuJSouJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSku" +
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSku" +
            "JSouJSkuJSouJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSouJSkuJSouJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSku" +
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouMzY3NTU0SUhFNDU3JSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSku" +
            "JSouJSkuJSouJSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuNDU3SUhFNTU0MzY4QT04XlhQem9jVEpAPTcwJSkuJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSktPjcwVEtAenBjXlhQQT04" +
            "MCsmHRoWKyYhQToyRzsuLiYlNTIyKysrKyoqKCkrJicpJigpNzc1MzMzKSssNjY2OTg3MTIxLjAwMjMyKCkrJScoKSorKysq" +
            "KisrMTM1IyYrQzsxQToyKSUgHRkWMCsmLigiNi8lLSchHBgWTi0nSRUYRiwjJB0YLSYfPTUrKyUfLiYbUUAoTj0lUD8nUD8o" +
            "UkIqLycdHhoVHxsWLicgLicgODAnMCkiIh0ZMi4rDw8TMCwpGhkXLykjNzAmKyUeKiQdLyslJiEbJSAcVjwvdTYuVD0wHhgU" +
            "JyIdJSAcLigiIx4ZJR8ZJB8YKiQeJSEbJyIcJyIdKCIcKCMdNikfKCIbKCQfKCMeHBkVPTc1QkFXOzUxJCAdLSghPTYrMy0k",
        ["inventory-and-character"] =
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouHhoWFBIPHBkWIx8bMCskIBwYHhsXEQ8NJyEZ" +
            "FREOGhcUHhsXLSgiJSEcHxsXFBIQHhoVJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouGhgW" +
            "HBsaHBoZHx0bIB4bIB4bIR8cGRcWFxUTIR0YIiEgJCIhJSQiJiQjIyIhJSIfFxUUJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuFBMRKiorICAgGRkZGBcYEhISHx8fGhoZFxYVEhEQFRUVFhYVFBQUFxcXGhkZFhUVEhEQ" +
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouFRQSNjY3ODc4NjY2KCcnJyYlMDAwIB8fFhUU" +
            "ISAeNzY2Ly4uKioqNDMzNzY2JSQkEhERJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouFhQT" +
            "Ozo7MzIyMC8uLi0tOjk5Li0sFhgWFxYVISAePjw7PTw8Pz8/ODc4PT09LCsrEhEQJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuFhQSOTg4RURFODc2Ly4uMTEyMjIzJSMhFxUUIiAeS0lJSEdHNzY2Ozo5REJBOjo6ExIS" +
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouFRMSLSwsS0pKV1ZWQkFBNjY2IyIiIB8fGBYV" +
            "JSMjR0ZGSEdIPDs7Li0tPTw8MjEyFRQTJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouFRMR" +
            "MjIyOzo6Tk1NPTw8LCsrOTg4IyAeFxUVHx0bMTAwOzo5QEBANjY2RkVGJiUlExIRJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuFhQTMTExRUREV1VVRkVFQkFCQkFBHRwcFxYVIiEhSUdHSklINzY2NTQ0QkFAMDAwEhEQ" +
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouFxUTMjEyV1ZXR0VEPDs7Pz4+Pz8/KSkpFxUU" +
            "JSQiQ0JCUVBRTk1OQUFBMjEyKCgoEhEQJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouFxUU" +
            "PDs7Ozo6PTw9Pj0+Pj4+NDQ0IyAfFxYVGxoYRERERUREOjk5MjExPTw8MzIxFBMTJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuFxUTNDM0MjIyNDQ0MzIyPDs7Ly4uGxoZFxUVGxoYPj08NDQ0MzIyMjIyOjk4KSgpExIR" +
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouFBMRNDMzMjIyKikpKSkoMjIyLS0tIiAeFxYU" +
            "GRgXNDMzPj0+REREPDs8LS0tJCQkEhEQJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouFhQS" +
            "KCgoPjw7R0ZHNTMzKCgnKyorIiEhFxUVHRwaMDAwOTc2PDs7NzY2MjExHh0dExIRJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuFRMRLy8vNzY2PDw8OTg5MjExJCMjIiIiFxYVHBsZOTg3Ly4uODc3NjU2MzIyIyMiERAP" +
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouFBIQODc4PDw8NDMzNTU1NDMzPDw9IB8fFxYV" +
            "HBoZLS0tMjExKSkpLi0tMTEwJCQkExMSJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouFhQS" +
            "IiEhKysrODc2MjEwKysrLSwtFhYVFxYVFhQTKCgoLy4vLi4uKCcnMjIyHRwdEhEQJSouJSkuJSouJSouJSkuJSouJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuFhQSHRwcNzY3Li4tIyIhIyMjHRwcFBMTFxYVFBIRNDMzLy8vKikpLS0tKikpFxcWEhEQ" +
            "JSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouFBMRLysoLi0tLy8vIyIiLS0tNjQ0GBcXFxYU" +
            "HBkVKScmKSgoLSwsKyoqLCssIiIiEhIRMzY3NTU0SUhFNDU3JSouJSkuJSouJSkuJSkuJSouJSkuJSouJSkuJSkuJSouFBIQ" +
            "IR0YHRwcGBgYFhYWFBQUHRwbExISFhQTGxcTGRcVGBcXGhoaLiwqS0dCLCklJCIfQT04XlhQem9jVEpAPTcwJSkuJSkuJSou" +
            "JSouJSkuJSouJSkuJSouJSouJSkuIyUoJigpKissLC0tLC0tKiwsKSorJCYoIiUnJCYoKCorKywsQzkvVEtAem9jXldQPzo0" +
            "MCsmHRoWKyYhQToyRzsuLiYlNTIyKysrKyoqKCkrJicpJigpNzc1MzMzKSssNjY2OTg3MTIxLjAwMjMyKCkrJScoKSorKysq" +
            "KisrMTM1IyYrQzsxQToyKSUgHRkWMCsmLigiNi8lLSchHBgWTi0nSRUYRiwjJB0YLSYfPTUrKyUfLiYbUUAoTj0lUD8nUD8o" +
            "UkIqLycdHhoVHxsWLSYeLicfODAnMCkiIh0ZMi4rDw8TMCwpGhkXLykjNzAmKyUeKiQdLyslJiEbJSAcVjwvdTYuVD0wHhgU" +
            "JyIdJSAcLigiIx4ZJR8ZJB8YKiQeJSEbJyIcJyIdKCIcJyIcNCcdJyEaKCQfKCMeHBkVPTc1QkFXOzUxJCAdLSghPTYrMy0k",
    };
}
