# The sign printed before a thaler amount, used by Fluent strings and guide pages
wg-currency-sign = Þ

# Display names for the thaler currency and its counterfeit, which Frontier left without strings
bank-currency-display-spesos = { $amount ->
        [one] thaler
       *[other] thalers
    }
bank-currency-display-spesos-fake = { $amount ->
        [one] thaller
       *[other] thallers
    }
